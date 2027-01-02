using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Travel;
using Content.Shared._WG.Performance;
using Content.Shared._WG.Psionics;
using Content.Shared.Actions;
using Content.Shared.Examine;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Focus;

/// <summary>
/// Powers a psion has to hold open: the Crush, the Grip, the Lance. It watches the psion (hurt, moved, lost sight of
/// the target, out of Holds) and says when the focus ends, and why. The power itself does everything else.
/// </summary>
public sealed partial class WGPsionicFocusSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;

    /// <summary>Moving this far from where the focus began breaks one that needs stillness.</summary>
    private const float StillSlack = 0.3f;
    private const float CheckSeconds = 0.2f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicFocusComponent, WGPsionHurtEvent>(OnHurt);
        SubscribeLocalEvent<WGPsionicFocusComponent, WGPsionicPowerUsedEvent>(OnPowerUsed);
        SubscribeLocalEvent<WGPsionicFocusComponent, WGPsionRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<WGPsionicFocusComponent, WGPsionicLetGoEvent>(OnLetGo);
        SubscribeLocalEvent<WGPsionicFocusComponent, WGPsionicEntityActionEvent>(OnUsedAgain, before: new[] { typeof(WGPsionicsSystem) });
    }

    /// <summary>
    /// Starts holding a power open, ending whatever the psion held before. <paramref name="drain"/> is Holds per second.
    /// One that <paramref name="toggles"/> stays lit on the wheel, and used again on the same target it lets go for nothing.
    /// </summary>
    public void Begin(
        EntityUid psion,
        ProtoId<WGPsionicPowerPrototype> power,
        EntityUid? target,
        TimeSpan time,
        bool needsSight = true,
        float range = 12f,
        bool needsStill = false,
        float drain = 0f,
        bool toggles = false)
    {
        End(psion, WGPsionicFocusEnd.Replaced);
        var focus = EnsureComp<WGPsionicFocusComponent>(psion);
        var xform = Transform(psion);
        focus.Power = power;
        focus.Target = target;
        focus.Until = _timing.CurTime + time;
        focus.NeedsSight = needsSight && target != null;
        focus.Range = range;
        focus.NeedsStill = needsStill;
        focus.At = xform.LocalPosition;
        focus.AtParent = xform.ParentUid;
        focus.Drain = Math.Max(0f, drain);
        focus.Drained = 0f;
        focus.Toggles = toggles;
        if (toggles)
            SetLit(psion, power, true);
    }

    /// <summary>Ends what a psion is holding open, if anything, and says so.</summary>
    public bool End(EntityUid psion, WGPsionicFocusEnd reason = WGPsionicFocusEnd.Released)
    {
        if (!TryComp<WGPsionicFocusComponent>(psion, out var focus))
            return false;

        var ev = new WGPsionicFocusEndedEvent(psion, focus.Power, focus.Target, reason);
        if (focus.Toggles)
            SetLit(psion, focus.Power, false);

        RemComp<WGPsionicFocusComponent>(psion);
        RaiseLocalEvent(psion, ref ev, true);
        return true;
    }

    /// <summary>Whether a psion is holding this power open, or any power if none is named.</summary>
    public bool IsFocused(EntityUid psion, ProtoId<WGPsionicPowerPrototype>? power = null)
    {
        return TryComp<WGPsionicFocusComponent>(psion, out var focus) && (power == null || focus.Power == power);
    }

    private void SetLit(EntityUid psion, ProtoId<WGPsionicPowerPrototype> power, bool lit)
    {
        if (TryComp<WGPsionComponent>(psion, out var comp) && comp.Actions.TryGetValue(power, out var action))
            _actions.SetToggled(action, lit);
    }

    private void OnUsedAgain(Entity<WGPsionicFocusComponent> ent, ref WGPsionicEntityActionEvent args)
    {
        if (args.Handled || !ent.Comp.Toggles || args.Power != ent.Comp.Power || args.Target != ent.Comp.Target)
            return;

        args.Handled = true;
        End(ent);
    }

    private void OnHurt(Entity<WGPsionicFocusComponent> ent, ref WGPsionHurtEvent args)
    {
        End(ent, WGPsionicFocusEnd.Hurt);
    }

    private void OnPowerUsed(Entity<WGPsionicFocusComponent> ent, ref WGPsionicPowerUsedEvent args)
    {
        if (args.Cost > 0 && args.Power.ID != ent.Comp.Power && args.Power.Parent != ent.Comp.Power)
            End(ent, WGPsionicFocusEnd.Replaced);
    }

    private void OnRemoved(Entity<WGPsionicFocusComponent> ent, ref WGPsionRemovedEvent args)
    {
        End(ent, WGPsionicFocusEnd.Incapacitated);
    }

    private void OnLetGo(Entity<WGPsionicFocusComponent> ent, ref WGPsionicLetGoEvent args)
    {
        End(ent, WGPsionicFocusEnd.Incapacitated);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var period = WGTickSpread.Period(_timing, CheckSeconds);
        var seconds = period / (float) _timing.TickRate;
        var tick = _timing.CurTick;
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGPsionicFocusComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var focus, out var xform))
        {
            if (!WGTickSpread.Due(uid, tick, period))
                continue;

            if (Broken(uid, focus, xform, seconds, now) is { } reason)
                End(uid, reason);
        }
    }

    /// <summary>Why a focus can't go on, if it can't.</summary>
    private WGPsionicFocusEnd? Broken(EntityUid uid, WGPsionicFocusComponent focus, TransformComponent xform, float seconds, TimeSpan now)
    {
        if (now >= focus.Until)
            return WGPsionicFocusEnd.Timeout;

        if (_bodies.CannotAct(uid))
            return WGPsionicFocusEnd.Incapacitated;

        if (focus.NeedsStill
            && (xform.ParentUid != focus.AtParent || (xform.LocalPosition - focus.At).LengthSquared() > StillSlack * StillSlack))
        {
            return WGPsionicFocusEnd.Moved;
        }

        if (focus.Target is { } target)
        {
            if (TerminatingOrDeleted(target))
                return WGPsionicFocusEnd.TargetGone;

            if (focus.NeedsSight && !_examine.InRangeUnOccluded(uid, target, focus.Range))
                return WGPsionicFocusEnd.LostSight;
        }

        if (focus.Drain <= 0f || !TryComp<WGPsionComponent>(uid, out var psion))
            return null;

        focus.Drained += focus.Drain * seconds;
        while (focus.Drained >= 1f)
        {
            if (psion.Holds <= 0)
                return WGPsionicFocusEnd.OutOfHolds;

            focus.Drained -= 1f;
            _psionics.SetHolds((uid, psion), psion.Holds - 1, psion.Debt);
        }

        return null;
    }
}
