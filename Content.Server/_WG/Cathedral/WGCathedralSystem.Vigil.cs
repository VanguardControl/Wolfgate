using System.Linq;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Lattice;
using Content.Shared.Mobs.Components;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Lattice;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral;

/// <summary>How the Cathedral wakes as anchors fall, opens after the Unstringing, and lets a Keystone become a Lantern after Tacet.</summary>
public sealed partial class WGCathedralSystem
{
    private static readonly SoundSpecifier VigilSound = new SoundCollectionSpecifier("ChurchBell");
    private static readonly Color VigilColour = Color.FromHex("#9b6dff");

    /// <summary>Watchers woken by each fallen anchor, and by each Keystone lifted.</summary>
    private const int WatchersPerAnchor = 2;
    private const int WatchersPerKeystone = 4;

    /// <summary>Tiles at which every sarcophagus opens on the evening the dead walk: before it is on anybody's screen.</summary>
    private const float Walks = 12f;

    /// <summary>The Lantern's hold: a local well like a relay's.</summary>
    private const float LanternStrength = 0.5f;

    [Dependency] private WGCathedralAlarmSystem _alarm = default!;

    private TimeSpan _nextVigil;

    private void InitializeVigil()
    {
        SubscribeLocalEvent<WGCathedralSleeperComponent, MapInitEvent>(OnSleeperInit);
    }

    private void OnSleeperInit(Entity<WGCathedralSleeperComponent> ent, ref MapInitEvent args)
    {
        if (!_random.Prob(ent.Comp.Share))
            ent.Comp.Rises = new();
    }

    /// <summary>Takes the Cathedral's Vigil up to match its map's Lattice, and opens any sarcophagus someone is near.</summary>
    private void UpdateVigil(TimeSpan now)
    {
        if (now < _nextVigil)
            return;

        _nextVigil = now + TimeSpan.FromSeconds(1);
        var cathedrals = EntityQueryEnumerator<WGCathedralGridComponent, TransformComponent>();
        while (cathedrals.MoveNext(out var grid, out var cathedral, out var xform))
        {
            if (!TryComp<WGLatticeFieldComponent>(_world.SectorOf(xform.MapUid), out var field))
                continue;

            var stage = field.Tacet ? WGCathedralVigil.Lantern
                : field.Unstrung ? WGCathedralVigil.Open
                : cathedral.AnchorsMourned > 0 ? WGCathedralVigil.Watchful
                : WGCathedralVigil.Quiet;
            if (stage > cathedral.Vigil)
                Wake((grid, cathedral), stage);
        }

        // Gathered first: opening one spawns its open form, which is a sleeper too.
        var walk = _feasts.On?.DeadWalk == true;
        var waking = new List<(EntityUid Uid, WGCathedralSleeperComponent Sleeper, TransformComponent Xform)>();
        var sleepers = EntityQueryEnumerator<WGCathedralSleeperComponent, TransformComponent>();
        while (sleepers.MoveNext(out var uid, out var sleeper, out var xform))
        {
            var here = HasComp<WGCathedralLayerComponent>(xform.MapUid);
            // While the alarm lasts they hear twice as far.
            var range = here && walk ? Walks : here && _alarm.Rung ? sleeper.Range * 2f : sleeper.Range;
            if ((sleeper.Rises.Count > 0 || here && walk && sleeper.Opened != null) && AnyoneNear(xform, range))
                waking.Add((uid, sleeper, xform));
        }

        foreach (var (uid, sleeper, xform) in waking)
        {
            if (sleeper.Rises.Count > 0)
                SpawnAtPosition(_random.Pick(sleeper.Rises), xform.Coordinates);
            if (sleeper.Opened is { } opened)
            {
                var open = SpawnAtPosition(opened, xform.Coordinates);
                _transform.SetLocalRotation(open, xform.LocalRotation);
            }

            QueueDel(uid);
        }
    }

    /// <summary>Whether a living player who isn't of the Choir stands within range.</summary>
    private bool AnyoneNear(TransformComponent xform, float range)
    {
        foreach (var mob in _lookup.GetEntitiesInRange<ActorComponent>(xform.Coordinates, range))
        {
            if (TryComp<MobStateComponent>(mob, out var state) && state.CurrentState == Shared.Mobs.MobState.Alive && !_world.Belongs(mob))
                return true;
        }

        return false;
    }

    /// <summary>Takes the Cathedral to a new stage of its Vigil and tells those aboard and in the Coda.</summary>
    private void Wake(Entity<WGCathedralGridComponent> grid, WGCathedralVigil stage)
    {
        grid.Comp.Vigil = stage;
        var key = stage switch
        {
            WGCathedralVigil.Watchful => "wg-cathedral-vigil-watchful",
            WGCathedralVigil.Open => "wg-cathedral-vigil-open",
            _ => "wg-cathedral-vigil-lantern",
        };

        foreach (var (session, mob) in InEarshot(grid))
        {
            _audio.PlayGlobal(VigilSound, Filter.SinglePlayer(session), false);
            _popup.PopupEntity(Loc.GetString(key), mob, session, Shared.Popups.PopupType.LargeCaution);
        }

        Log.Info($"The Cathedral {ToPrettyString(grid)} wakes: {stage}.");
    }

    /// <summary>A primary anchor fell: every Cathedral on its map tolls and wakes some of its watchers.</summary>
    private void MournAnchor(EntityUid map)
    {
        var cathedrals = EntityQueryEnumerator<WGCathedralGridComponent, TransformComponent>();
        while (cathedrals.MoveNext(out var grid, out var cathedral, out var xform))
        {
            if (_world.SectorOf(xform.MapUid) != map)
                continue;

            cathedral.AnchorsMourned++;
            WakeWatchers(grid, WatchersPerAnchor, knightsFirst: false);
            foreach (var (session, mob) in InEarshot(grid))
            {
                _audio.PlayGlobal(BellSound, Filter.SinglePlayer(session), false);
                _popup.PopupEntity(Loc.GetString("wg-cathedral-vigil-mourns"), mob, session, Shared.Popups.PopupType.Medium);
            }
        }
    }

    /// <summary>Wakes up to a number of the grid's watchers as Remade, knights or gargoyles first.</summary>
    public int WakeWatchers(EntityUid grid, int count, bool knightsFirst)
    {
        var watchers = new List<(EntityUid Uid, WGCathedralWatcherComponent Comp, TransformComponent Xform)>();
        var query = EntityQueryEnumerator<WGCathedralWatcherComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var watcher, out var xform))
        {
            if (xform.GridUid == grid && watcher.Rises.Count > 0 && !TerminatingOrDeleted(uid))
                watchers.Add((uid, watcher, xform));
        }

        _random.Shuffle(watchers);
        var woken = 0;
        foreach (var (uid, watcher, xform) in watchers.OrderBy(w => w.Comp.Knight != knightsFirst).Take(count))
        {
            SpawnAtPosition(_random.Pick(watcher.Rises), xform.Coordinates);
            QueueDel(uid);
            woken++;
        }

        return woken;
    }

    /// <summary>The first time an altar's Keystone leaves it, the knights step down to take it back.</summary>
    private void OnKeystoneLifted(Entity<WGCathedralAltarComponent> altar, EntityUid grid)
    {
        altar.Comp.Lifted = true;
        for (var up = altar.Comp.Current ?? EntityUid.Invalid; up.IsValid(); up = Transform(up).ParentUid)
        {
            if (HasComp<ActorComponent>(up))
                _faces.Count(up, WGFaceTally.Keystone);
        }

        var woken = WakeWatchers(grid, WatchersPerKeystone, knightsFirst: true);
        if (woken == 0)
            return;

        foreach (var (session, mob) in PlayersOn(grid))
            _popup.PopupEntity(Loc.GetString("wg-cathedral-watchers-wake"), mob, session, Shared.Popups.PopupType.LargeCaution);
    }

    /// <summary>After Tacet a Keystone can't restring anything; set down on any grid, it becomes a Lantern.</summary>
    private bool TrySetLantern(Entity<WGKeystoneComponent> stone, EntityUid user)
    {
        if (Transform(user).MapUid is not { } map || !TryComp<WGLatticeFieldComponent>(map, out var field) || !field.Tacet)
            return false;

        if (Transform(user).GridUid is not { } grid)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-lantern-nowhere"), user, user);
            return true;
        }

        var lantern = SpawnAtPosition("WGCathedralLantern", Transform(user).Coordinates);
        var anchor = EnsureComp<WGLatticeAnchorComponent>(lantern);
        anchor.Primary = false;
        anchor.Active = true;
        anchor.Strength = LanternStrength;
        EnsureComp<WGLatticeHavenComponent>(lantern);
        QueueDel(stone);
        _lattice.RefreshAnchors(map);

        _chat.DispatchGlobalAnnouncement(Loc.GetString("wg-cathedral-lantern-lit", ("place", Name(grid))),
            Loc.GetString("wg-cathedral-sender"), true, VigilSound, VigilColour);
        return true;
    }
}
