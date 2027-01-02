using Content.Server._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.Actions;
using Content.Shared.Body.Organ;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Echo;

/// <summary>
/// Read: a looking psion who has it sees every living mind near them, through walls, as a light coloured by how it is. The one
/// they use it on they see wherever it goes, whether they look or not, and what it means to do. Only positions and states are
/// sent, never the entities.
/// </summary>
public sealed partial class WGPsionicReadSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;

    public const string Read = "WGPsionicRead";

    /// <summary>How far, in tiles, a looking psion reads minds.</summary>
    public const float Range = 10f;

    /// <summary>How long after being hurt or stunned a mind still reads as afraid.</summary>
    private static readonly TimeSpan AfraidFor = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(0.25);

    private readonly Dictionary<EntityUid, (FixedPoint2 Damage, TimeSpan? Rose, TimeSpan Seen)> _seen = new();
    private readonly HashSet<Entity<MobStateComponent>> _near = new();
    private readonly List<EntityUid> _ending = new();
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        InitializeMark();
    }

    /// <summary>The minds a psion reads right now, as they would be sent; empty unless they have Read.</summary>
    public List<WGPsionicMindLight> Minds(EntityUid psion)
    {
        var minds = new List<WGPsionicMindLight>();
        if (!TryComp<WGPsionComponent>(psion, out var comp) || !comp.Powers.Contains(Read))
            return minds;

        var xform = Transform(psion);
        if (xform.MapUid is not { } map)
            return minds;

        var now = _timing.CurTime;
        var netMap = GetNetEntity(map);
        var marked = Marked(psion);
        _near.Clear();
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(psion, xform), Range, _near);
        foreach (var mob in _near)
        {
            // An Angler isn't a mind, and a light would only cover it. A positronic brain in a body is read as that body.
            if (mob.Owner == psion || mob.Owner == marked || _mobState.IsDead(mob, mob.Comp) || HasComp<WGPsionicAnglerComponent>(mob)
                || TryComp<OrganComponent>(mob, out var organ) && organ.Body != null)
                continue;

            minds.Add(new WGPsionicMindLight(netMap, _transform.GetWorldPosition(mob), StateOf(mob, now), false, false, default));
        }

        if (MarkedLight(psion, now) is { } light)
            minds.Add(light);

        return minds;
    }

    /// <summary>The one mind they are reading, while it lives and is on the same map.</summary>
    private WGPsionicMindLight? MarkedLight(EntityUid psion, TimeSpan now)
    {
        if (Marked(psion) is not { } target || TerminatingOrDeleted(target) || Transform(psion).MapUid is not { } map
            || Transform(target).MapUid != map || !TryComp<MobStateComponent>(target, out var state) || _mobState.IsDead(target, state))
            return null;

        var at = _transform.GetWorldPosition(target);
        var harm = MeansHarm(target);
        var meant = harm && Means(target) is { } victim && Transform(victim).MapUid == map ? _transform.GetWorldPosition(victim) : at;
        return new WGPsionicMindLight(GetNetEntity(map), at, StateOf((target, state), now), true, harm, meant);
    }

    /// <summary>How a mind reads: dying, afraid, hurt or calm.</summary>
    public WGPsionicMindState StateOf(Entity<MobStateComponent> mob, TimeSpan now)
    {
        if (mob.Comp.CurrentState == MobState.Critical)
            return WGPsionicMindState.Dying;

        var damage = TryComp<DamageableComponent>(mob, out var damageable) ? damageable.TotalDamage : FixedPoint2.Zero;
        TimeSpan? rose = null;
        if (_seen.TryGetValue(mob, out var seen))
            rose = damage > seen.Damage ? now : seen.Rose;

        _seen[mob] = (damage, rose, now);
        if (rose is { } hurt && now - hurt < AfraidFor || HasComp<StunnedComponent>(mob) || HasComp<KnockedDownComponent>(mob))
            return WGPsionicMindState.Afraid;

        if (_thresholds.TryGetThresholdForState(mob, MobState.Critical, out var critical)
            && damage >= critical.Value / 3)
            return WGPsionicMindState.Hurt;

        return WGPsionicMindState.Calm;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Period;

        _ending.Clear();
        var marks = EntityQueryEnumerator<WGPsionicReadMarkComponent>();
        while (marks.MoveNext(out var uid, out var mark))
        {
            if (now >= mark.Until || TerminatingOrDeleted(mark.Target) || _mobState.IsDead(mark.Target))
            {
                _ending.Add(uid);
                continue;
            }

            Watch((uid, mark));
            if (!HasComp<WGPsionicLookingComponent>(uid) && TryComp<ActorComponent>(uid, out var reader) && MarkedLight(uid, now) is { } light)
                RaiseNetworkEvent(new WGPsionicReadSightEvent(new List<WGPsionicMindLight> { light }), reader.PlayerSession);
        }

        foreach (var uid in _ending)
            RemComp<WGPsionicReadMarkComponent>(uid);

        var lookers = EntityQueryEnumerator<WGPsionicLookingComponent, WGPsionComponent, ActorComponent>();
        while (lookers.MoveNext(out var uid, out _, out var psion, out var actor))
        {
            if (!psion.Powers.Contains(Read))
                continue;

            RaiseNetworkEvent(new WGPsionicReadSightEvent(Minds(uid)), actor.PlayerSession);
        }

        // Forget minds nobody has read for a while.
        if (_seen.Count > 256)
        {
            _ending.Clear();
            foreach (var (uid, seen) in _seen)
            {
                if (now - seen.Seen > TimeSpan.FromSeconds(10))
                    _ending.Add(uid);
            }

            foreach (var uid in _ending)
                _seen.Remove(uid);
        }
    }

    private void SetToggled(EntityUid psion, bool on)
    {
        if (TryComp<WGPsionComponent>(psion, out var comp) && comp.Actions.TryGetValue(Read, out var action))
            _actions.SetToggled(action, on);
    }
}
