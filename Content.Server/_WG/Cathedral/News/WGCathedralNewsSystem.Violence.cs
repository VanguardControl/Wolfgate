using System.Numerics;
using Content.Server._WG.Cathedral.Music;
using Content.Server._WG.Cathedral.People;
using Content.Server.Explosion.Components;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Sound.Components;
using Content.Shared._WG.Explosion;
using Content.Shared.CombatMode;
using Content.Shared.Destructible;
using Content.Shared.Explosion.Components;
using Content.Shared.Explosion.Components.OnTrigger;
using Content.Shared.Flash;
using Content.Shared.Flash.Components;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.News;

/// <summary>What the Shard's people make of a blast, of a flash, of a shove and of something broken.</summary>
public sealed partial class WGCathedralNewsSystem
{
    /// <summary>How much longer than after anything else they keep their eyes open after a blast.</summary>
    private static readonly TimeSpan Aghast = TimeSpan.FromSeconds(20);

    /// <summary>For how long after a blow it is that blow which has broken something.</summary>
    private static readonly TimeSpan Struck = TimeSpan.FromSeconds(1);

    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private WGLastBlowSystem _blows = default!;

    private void InitializeViolence()
    {
        SubscribeLocalEvent<ExplosionShockwaveEvent>(OnBlast);
        SubscribeLocalEvent<TriggerEvent>(OnTriggered);
        SubscribeLocalEvent<WGWatcherComponent, AfterFlashedEvent>(OnFlashed);
        SubscribeLocalEvent<WGWatcherComponent, DisarmedEvent>(OnShoved);
        SubscribeLocalEvent<WGHeardBreakingComponent, AttackedEvent>((ent, ref args) => Strike(ent, args.User));
        SubscribeLocalEvent<WGHeardBreakingComponent, ThrowHitByEvent>((ent, ref args) => Strike(ent, args.User));
        SubscribeLocalEvent<WGHeardBreakingComponent, BreakageEventArgs>((ent, ref _) => Break(ent));
        SubscribeLocalEvent<WGHeardBreakingComponent, DestructionEventArgs>((ent, ref _) => Break(ent));
    }

    private void OnBlast(ref ExplosionShockwaveEvent args)
    {
        if (_maps.TryGetMap(args.Epicenter.MapId, out var map) && _world.OnWorld(map))
            Bang(map.Value, args.Epicenter, args.Cause);
    }

    /// <summary>A flashbang, and one that throws pieces about, is as loud as any other grenade. One that only opens is somebody's as well.</summary>
    private void OnTriggered(TriggerEvent args)
    {
        var bang = args.Triggered;
        var loud = HasComp<ProjectileGrenadeComponent>(bang) || HasComp<FlashOnTriggerComponent>(bang) && HasComp<DeleteOnTriggerComponent>(bang);
        if (!loud && !HasComp<ScatteringGrenadeComponent>(bang) || Transform(bang).MapUid is not { } map || !_world.OnWorld(map))
            return;

        _blows.GoesOff(bang, args.User);
        // What explodes as well is heard for that.
        if (!loud || HasComp<ExplodeOnTriggerComponent>(bang))
            return;

        var at = _transform.GetMapCoordinates(bang);
        _canon.Bang(at, CompOrNull<SoundOnTriggerComponent>(bang)?.Sound ?? CompOrNull<EmitSoundOnTriggerComponent>(bang)?.Sound);
        Bang(map, at, bang);
    }

    /// <summary>A blast carries as far as a shot. Everybody opens their eyes and looks there, and those near whoever's it was know who that is.</summary>
    private void Bang(EntityUid map, MapCoordinates place, EntityUid? cause)
    {
        _procession.Disturb(place);
        var at = place.Position;
        var walkers = EntityQueryEnumerator<WGWatcherComponent, WGTimetableWalkerComponent, TransformComponent>();
        while (walkers.MoveNext(out var uid, out var watcher, out var walker, out var xform))
        {
            if (watcher.Beadle || xform.MapUid != map || !_mobs.IsAlive(uid) || IsShaken(uid)
                || (_transform.GetWorldPosition(xform) - at).Length() > WGSuspicion.ShotReach)
                continue;

            RemComp<WGListeningComponent>(uid);
            _table.Lose((uid, walker));
            _table.Trouble((uid, walker), Aghast);
            _face.TryFaceCoordinates(uid, at);
        }

        if (_blows.WhoseBlast(cause) is { } by)
            Heard(by, WGSuspicion.Shot, WGSuspicion.BlowReach);
    }

    /// <summary>Whoever is flashed knows by whom, though they see nobody until it wears off.</summary>
    private void OnFlashed(Entity<WGWatcherComponent> ent, ref AfterFlashedEvent args)
    {
        if (args.Target != ent.Owner || !_mobs.IsAlive(ent) || _blows.WhoseFlash(args.User, args.Used) is not { } user)
            return;

        var by = _world.Outside(_numob.Attacker(user));
        if (!TryComp<WGCathedralVisitorComponent>(by, out var visitor))
            return;

        Tell(by, WGSuspicion.Broke, WGSuspicion.ShoveReach);
        RemComp<WGListeningComponent>(ent);
        Set(ent, (by, visitor), Math.Max(ent.Comp.Known.GetValueOrDefault(by), WGSuspicion.Hunted), _timing.CurTime);
    }

    /// <summary>Whoever is shoved opens their eyes and looks round for who it was. Nobody is hunted for one shove, but it is violence like the rest.</summary>
    private void OnShoved(Entity<WGWatcherComponent> ent, ref DisarmedEvent args)
    {
        if (!HasComp<WGCathedralVisitorComponent>(args.Source))
            return;

        Tell(args.Source, WGSuspicion.Broke, WGSuspicion.ShoveReach);
        Heard(args.Source, WGSuspicion.Shove, WGSuspicion.ShoveReach);
    }

    private void Strike(Entity<WGHeardBreakingComponent> ent, EntityUid? by)
    {
        (ent.Comp.By, ent.Comp.At) = (by, _timing.CurTime);
    }

    /// <summary>A shot and a blast are heard anyway, so this is for whoever takes an axe to it or throws something.</summary>
    private void Break(Entity<WGHeardBreakingComponent> ent)
    {
        if (ent.Comp.By is { } by && _timing.CurTime - ent.Comp.At < Struck)
            Heard(by, WGSuspicion.Broke, WGSuspicion.BlowReach);
    }
}
