using System.Numerics;
using Content.Server._WG.Lattice;
using Content.Shared._WG.Lattice;
using Content.Shared.Interaction.Events;
using Content.Server.Shuttles.Components;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Audio;
using Robust.Shared.Player;

namespace Content.Server._WG.Cathedral;

/// <summary>The Keystone: the altar grows another an hour after the last left. Carrying one draws hunters, and using it on a dead anchor's station raises it.</summary>
public sealed partial class WGCathedralSystem
{
    private static readonly SoundSpecifier TakenSound = new SoundCollectionSpecifier("ChurchBell");
    private static readonly TimeSpan LeviathanEvery = TimeSpan.FromMinutes(10);

    /// <summary>Each anchor station's name and IFF colour while it stood, so a raised anchor can have them back.</summary>
    private readonly Dictionary<EntityUid, (string Name, Color? Iff)> _stations = new();

    /// <summary>What each dead anchor station lost: its core's kind, name, place and strength.</summary>
    private readonly Dictionary<EntityUid, (string Proto, string Name, Vector2 Local, float Strength)> _breached = new();

    /// <summary>Raised anchors whose hold is still fading back in.</summary>
    private readonly List<(EntityUid Core, float Target, TimeSpan Start)> _raising = new();

    private TimeSpan _nextKeystone;

    private void InitializeKeystone()
    {
        SubscribeLocalEvent<WGCathedralAltarComponent, MapInitEvent>(OnAltarMapInit);
        SubscribeLocalEvent<WGKeystoneComponent, UseInHandEvent>(OnKeystoneUsed);
        SubscribeLocalEvent<WGLatticeBreachEvent>(OnAnchorLost);
    }

    /// <summary>Remembers every anchor station's name and IFF colour before any of them falls.</summary>
    private void SnapshotStations()
    {
        var stations = EntityQueryEnumerator<WGLatticeAnchorStationComponent, TransformComponent>();
        while (stations.MoveNext(out var grid, out var station, out _))
        {
            if (!TerminatingOrDeleted(station.Core) && !_stations.ContainsKey(grid))
                _stations[grid] = (Name(grid), CompOrNull<IFFComponent>(grid)?.Color);
        }
    }

    private void OnAnchorLost(ref WGLatticeBreachEvent args)
    {
        var core = args.Anchor;
        var anchor = CompOrNull<WGLatticeAnchorComponent>(core);
        if (anchor?.Primary == true && Transform(core).MapUid is { } map)
            MournAnchor(map);

        if (Transform(core).GridUid is not { } grid || MetaData(core).EntityPrototype is not { } proto)
            return;

        _breached[grid] = (proto.ID, Name(core), Transform(core).LocalPosition, anchor?.Strength ?? 1f);
    }

    private void OnAltarMapInit(Entity<WGCathedralAltarComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Current = SpawnAtPosition(ent.Comp.Keystone, Transform(ent).Coordinates);
    }

    private void UpdateKeystone(TimeSpan now)
    {
        RampRaisedAnchors(now);
        if (now < _nextKeystone)
            return;

        _nextKeystone = now + TimeSpan.FromSeconds(5);
        var altars = EntityQueryEnumerator<WGCathedralAltarComponent, TransformComponent>();
        while (altars.MoveNext(out var uid, out var altar, out var xform))
        {
            var home = xform.GridUid;
            if (altar.Current is { } stone && !TerminatingOrDeleted(stone))
            {
                // Lifted off the altar, it wakes the watchers once; it regrows only once it has left the Cathedral.
                if (!altar.Lifted && home is { } cathedral
                    && (_transform.GetWorldPosition(stone) - _transform.GetWorldPosition(xform)).Length() > 1.5f)
                    OnKeystoneLifted((uid, altar), cathedral);

                // Carried down to the crypts, it hasn't left.
                if (Transform(stone).GridUid == home || _world.OnWorld(Transform(stone).MapUid))
                {
                    altar.GoneSince = null;
                    continue;
                }
            }

            altar.GoneSince ??= now;
            var unstrung = CompOrNull<WGLatticeFieldComponent>(_world.SectorOf(xform.MapUid))?.Unstrung == true;
            if (now - altar.GoneSince < (unstrung ? altar.RegrowUnstrung : altar.Regrow))
                continue;

            altar.Current = SpawnAtPosition(altar.Keystone, xform.Coordinates);
            altar.GoneSince = null;
            altar.Lifted = false;
        }

        var stones = EntityQueryEnumerator<WGKeystoneComponent, TransformComponent>();
        while (stones.MoveNext(out var uid, out var keystone, out var xform))
        {
            var onCathedral = HasComp<WGCathedralGridComponent>(xform.GridUid) || _world.OnWorld(xform.MapUid);
            if (!onCathedral && !keystone.Announced)
            {
                keystone.Announced = true;
                _chat.DispatchGlobalAnnouncement(Loc.GetString("wg-cathedral-keystone-taken"),
                    Loc.GetString("wg-cathedral-sender"), true, TakenSound, Color.FromHex("#9b6dff"));
            }

            // The leviathan follows the ship that carries it through the Coda.
            if (onCathedral || xform.GridUid is not { } ship || !HasComp<ShuttleComponent>(ship) || now < keystone.NextLeviathan)
                continue;

            var point = _transform.GetMapCoordinates(ship);
            if (_lattice.BandOf(point, out var profile) != null && profile != null && xform.MapUid is { } map
                && _lattice.Locate(map, point.Position).Band >= profile.HazardBand)
            {
                keystone.NextLeviathan = now + LeviathanEvery;
                _hazards.StartLeviathan(ship, profile);
            }
        }
    }

    private void OnKeystoneUsed(Entity<WGKeystoneComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var user = args.User;
        if (TrySetLantern(ent, user))
            return;

        if (Transform(user).GridUid is not { } grid || !TryComp<WGLatticeAnchorStationComponent>(grid, out var station))
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-keystone-nowhere"), user, user);
            return;
        }

        if (TryComp<WGLatticeAnchorComponent>(station.Core, out var standing) && standing.Active && !TerminatingOrDeleted(station.Core))
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-keystone-holds"), user, user);
            return;
        }

        if (!_breached.TryGetValue(grid, out var lost))
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-keystone-nowhere"), user, user);
            return;
        }

        var (name, iff) = _stations.TryGetValue(grid, out var snapshot)
            ? snapshot
            : (Loc.GetString("wg-lattice-station-name", ("anchor", lost.Name)), (Color?) null);
        var core = _lattice.RaiseAnchor(grid, lost.Proto, lost.Name, lost.Local, 0f, name, iff);
        _raising.Add((core, lost.Strength, _timing.CurTime));
        _breached.Remove(grid);
        QueueDel(ent);

        _chat.DispatchGlobalAnnouncement(Loc.GetString("wg-cathedral-keystone-raised", ("anchor", lost.Name)),
            Loc.GetString("wg-cathedral-sender"), true, TakenSound, Color.FromHex("#9b6dff"));
        if (Transform(grid).MapUid is { } map)
            _lattice.TryRestring(map);
        // An anchor raised while the Shard is up sends it home early.
        _world.Hurry(_proto.Index(Default).KeystoneLeaves);
    }

    /// <summary>A raised anchor's hold fades back in over the same time a lost one takes to fade out.</summary>
    private void RampRaisedAnchors(TimeSpan now)
    {
        var fade = Math.Max(1f, _config.GetCVar(WGLatticeEndgameCVars.AnchorFade));
        for (var i = _raising.Count - 1; i >= 0; i--)
        {
            var (core, target, start) = _raising[i];
            if (TerminatingOrDeleted(core) || !TryComp<WGLatticeAnchorComponent>(core, out var anchor))
            {
                _raising.RemoveAt(i);
                continue;
            }

            var share = Math.Clamp((float) (now - start).TotalSeconds / fade, 0f, 1f);
            anchor.Strength = target * share;
            if (share >= 1f)
                _raising.RemoveAt(i);
        }
    }
}
