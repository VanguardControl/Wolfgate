using System.Numerics;
using Content.Server._WG.Psionics.Hush;
using Content.Server._WG.Psionics.Travel;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Administration.Logs;
using Content.Server.Ghost.Roles.Components;
using Content.Server.NPC;
using Content.Server.NPC.Systems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared.Database;
using Content.Shared.Maps;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Physics;
using Content.Shared.Weapons.Melee.Events;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Echo;

/// <summary>
/// Summon's Angler: offered to ghosts, else an NPC that follows its psion and turns on whoever hurts them. It is
/// leashed to the psion, seen only by psions until it strikes, and comes apart into hexes when its time is up.
/// </summary>
public sealed partial class WGPsionicAnglerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private EyeSystem _eye = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WGPsionicUndertowSystem _undertow = default!;
    [Dependency] private WGPsionicHushSystem _hush = default!;

    private const CollisionGroup Blocking = CollisionGroup.Impassable | CollisionGroup.HighImpassable;
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(0.25);

    private readonly List<EntityUid> _ending = new();
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicAnglerComponent, GetVisMaskEvent>(OnGetVisMask);
        SubscribeLocalEvent<WGPsionicAnglerComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<WGPsionicAnglerComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<WGPsionicAnglerComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGPsionHurtEvent>(OnPsionHurt);
        SubscribeLocalEvent<WGPsionRemovedEvent>(OnPsionRemoved);
        SubscribeLocalEvent<WGPsionicLetGoEvent>(OnLetGo);
    }

    /// <summary>The Angler bound to this psion, if one is out.</summary>
    public EntityUid? AnglerOf(EntityUid psion)
    {
        var query = EntityQueryEnumerator<WGPsionicAnglerComponent>();
        while (query.MoveNext(out var uid, out var angler))
        {
            if (angler.Psion == psion && !TerminatingOrDeleted(uid))
                return uid;
        }

        return null;
    }

    /// <summary>Calls an Angler for the psion at a free spot. Null, with a refusal, if one is already out or the spot is taken.</summary>
    public EntityUid? Summon(EntityUid psion, EntityCoordinates at, EntProtoId proto, TimeSpan life, TimeSpan offer, Color colour, out string? refusal)
    {
        refusal = null;
        if (AnglerOf(psion) != null)
        {
            refusal = Loc.GetString("wg-psionics-summon-already");
            return null;
        }

        if (_turf.GetTileRef(at) is not { } tile || _turf.IsSpace(tile) || _turf.IsTileBlocked(tile, Blocking))
        {
            refusal = Loc.GetString("wg-psionics-summon-no-room");
            return null;
        }

        var now = _timing.CurTime;
        var uid = SpawnAtPosition(proto, _turf.GetTileCenter(tile));
        var angler = EnsureComp<WGPsionicAnglerComponent>(uid);
        angler.Psion = psion;
        angler.Colour = colour;
        angler.Until = now + life;
        angler.OfferUntil = now + offer;
        Dirty(uid, angler);
        _light.SetColor(uid, colour);

        _undertow.SetInUndertow(uid, true);
        _eye.RefreshVisibilityMask(uid);
        _npc.SetBlackboard(uid, NPCBlackboard.FollowTarget, new EntityCoordinates(psion, Vector2.Zero));
        _faction.IgnoreEntity(uid, psion);
        _psionics.Shimmer(Transform(uid).Coordinates, colour, 1.2f, 0.8f);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium,
            $"{ToPrettyString(psion):player} summoned an Angler {ToPrettyString(uid)} for {life.TotalSeconds} seconds");
        return uid;
    }

    /// <summary>Unmakes an Angler: it comes apart into hexes.</summary>
    public void Dissolve(Entity<WGPsionicAnglerComponent> ent)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _psionics.Shimmer(Transform(ent).Coordinates, ent.Comp.Colour, 1.2f, 1f);
        QueueDel(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Period;
        _ending.Clear();
        var query = EntityQueryEnumerator<WGPsionicAnglerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var angler, out var xform))
        {
            if (now >= angler.Until
                || angler.Psion is not { } psion
                || TerminatingOrDeleted(psion)
                || !HasComp<WGPsionComponent>(psion)
                || TryComp<MobStateComponent>(psion, out var state) && state.CurrentState == MobState.Dead)
            {
                _ending.Add(uid);
                continue;
            }

            if (angler.Offered && now >= angler.OfferUntil)
            {
                angler.Offered = false;
                RemComp<GhostTakeoverAvailableComponent>(uid);
                RemComp<GhostRoleComponent>(uid);
            }

            if (angler.RevealedUntil is { } revealed && now >= revealed)
            {
                angler.RevealedUntil = null;
                _undertow.SetInUndertow(uid, true);
            }

            // The leash: past it, the Angler is pulled back to its psion's side.
            var psionXform = Transform(psion);
            var here = _transform.GetMapCoordinates(uid, xform);
            var there = _transform.GetMapCoordinates(psion, psionXform);
            if (here.MapId != there.MapId || (here.Position - there.Position).Length() > angler.Leash)
            {
                _transform.SetCoordinates(uid, psionXform.Coordinates);
                _psionics.Shimmer(psionXform.Coordinates, angler.Colour, 0.8f, 0.5f);
            }
        }

        foreach (var uid in _ending)
        {
            if (TryComp<WGPsionicAnglerComponent>(uid, out var angler))
                Dissolve((uid, angler));
        }
    }

    private void OnGetVisMask(Entity<WGPsionicAnglerComponent> ent, ref GetVisMaskEvent args)
    {
        args.VisibilityMask |= WGPsionics.UndertowLayer;
    }

    /// <summary>Its touch is cold and silencing, and it shows the Angler to everyone for a moment.</summary>
    private void OnMeleeHit(Entity<WGPsionicAnglerComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.HitEntities.Count == 0)
            return;

        foreach (var hit in args.HitEntities)
        {
            if (hit != ent.Comp.Psion && HasComp<MobStateComponent>(hit))
                _hush.Hush(hit, TimeSpan.FromSeconds(ent.Comp.HushSeconds), ent);
        }

        if (ent.Comp.RevealedUntil == null)
            _undertow.SetInUndertow(ent, false);

        ent.Comp.RevealedUntil = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.RevealSeconds);
    }

    private void OnMindAdded(Entity<WGPsionicAnglerComponent> ent, ref MindAddedMessage args)
    {
        ent.Comp.Offered = false;
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium,
            $"{ToPrettyString(ent):player} took the Angler bound to {(ent.Comp.Psion is { } psion ? ToPrettyString(psion) : "nobody")}");
    }

    private void OnMobState(Entity<WGPsionicAnglerComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            Dissolve(ent);
    }

    /// <summary>Whoever hurts the psion becomes the Angler's quarry.</summary>
    private void OnPsionHurt(ref WGPsionHurtEvent args)
    {
        if (args.Origin is not { } origin
            || AnglerOf(args.Psion) is not { } angler
            || origin == angler
            || origin == args.Psion
            || !HasComp<MobStateComponent>(origin))
            return;

        _faction.AggroEntity(angler, origin);
    }

    private void OnPsionRemoved(ref WGPsionRemovedEvent args)
    {
        Dismiss(args.Psion);
    }

    private void OnLetGo(ref WGPsionicLetGoEvent args)
    {
        Dismiss(args.Psion);
    }

    private void Dismiss(EntityUid psion)
    {
        if (AnglerOf(psion) is { } angler && TryComp<WGPsionicAnglerComponent>(angler, out var comp))
            Dissolve((angler, comp));
    }
}
