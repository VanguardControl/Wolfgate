using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Stasis;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Strain;
using Content.Shared.Actions;
using Content.Shared.Examine;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Strain;

/// <summary>
/// Just once more. The first time in a burnout that somebody near the Esper goes down or dies, and the Esper knows a power
/// that could have helped, there is one chance that they still can. It is rolled then and never on a button press.
/// </summary>
public sealed partial class WGPsionicLastChanceSystem : EntitySystem
{
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicLifeTradeSystem _trade = default!;
    [Dependency] private WGPsionicStasisSystem _stasis = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;

    private static readonly ProtoId<WGPsionicPowerPrototype> Barrier = "WGPsionicBarrier";
    private static readonly EntProtoId Button = "WGActionPsionicLastChance";

    /// <summary>How near somebody has to be, and in sight, to be somebody the Esper could have helped.</summary>
    private const float Reach = 8f;

    /// <summary>How long each opening lasts. A life takes longer to give.</summary>
    private static readonly TimeSpan ShieldFor = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan LifeFor = TimeSpan.FromSeconds(60);

    /// <summary>The Barrier it raises: an ordinary one, on somebody else.</summary>
    private static readonly TimeSpan BarrierFor = TimeSpan.FromSeconds(20);
    private const float BarrierAmount = 150f;
    private const float BarrierRadius = 0.8f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGPsionicLastChanceComponent, WGPsionicLastChanceActionEvent>(OnPressed);
        SubscribeLocalEvent<WGPsionicLastChanceComponent, ComponentShutdown>(OnShutdown);
    }

    /// <summary>One Esper's turn, with their Holds. The roll is over when their burnout is.</summary>
    public void Tick(Entity<WGPsionComponent> ent, TimeSpan now)
    {
        if (!TryComp<WGPsionicLastChanceComponent>(ent, out var chance))
            return;

        if (ent.Comp.BurnoutRemaining <= 0f)
            RemCompDeferred(ent, chance);
        else if (chance.Kind != WGPsionicLastChance.None && now >= chance.Until)
            Pass((ent, chance));
    }

    private void OnMobState(MobStateChangedEvent args)
    {
        var kind = args.NewMobState switch
        {
            MobState.Critical when args.OldMobState == MobState.Alive => WGPsionicLastChance.Shield,
            MobState.Dead => WGPsionicLastChance.Life,
            _ => WGPsionicLastChance.None,
        };

        // Only somebody who is really there: nobody burns out twice over a mouse.
        if (kind == WGPsionicLastChance.None || !HasComp<ActorComponent>(args.Target))
            return;

        var query = EntityQueryEnumerator<WGPsionComponent>();
        while (query.MoveNext(out var uid, out var psion))
        {
            if (psion.BurnoutRemaining > 0f && uid != args.Target && !HasComp<WGPsionicLastChanceComponent>(uid)
                && Could((uid, psion), args.Target, kind))
                Roll((uid, psion), args.Target, kind);
        }
    }

    /// <summary>Whether this is somebody they would have helped, with a power they know.</summary>
    private bool Could(Entity<WGPsionComponent> ent, EntityUid target, WGPsionicLastChance kind)
    {
        if (ent.Comp.Chrome || _bodies.CannotAct(ent) || WGPsionicsSystem.Stilled(ent.Comp, _timing.CurTime)
            || !_transform.InRange(ent.Owner, target, Reach) || !_examine.InRangeUnOccluded(ent.Owner, target, Reach))
            return false;

        return kind == WGPsionicLastChance.Shield
            ? ent.Comp.Powers.Contains(Barrier)
            : _trade.Knows(ent.Comp);
    }

    private void Roll(Entity<WGPsionComponent> ent, EntityUid target, WGPsionicLastChance kind)
    {
        var chance = AddComp<WGPsionicLastChanceComponent>(ent);
        if (_random.Prob(Math.Clamp(_cfg.GetCVar(WGPsionicsCVars.LastChance), 0f, 1f)))
            Open((ent, chance), target, kind);
    }

    /// <summary>Gives them the opening and the button for it.</summary>
    public void Open(Entity<WGPsionicLastChanceComponent> ent, EntityUid target, WGPsionicLastChance kind)
    {
        ent.Comp.Kind = kind;
        ent.Comp.Target = target;
        ent.Comp.Until = _timing.CurTime + (kind == WGPsionicLastChance.Shield ? ShieldFor : LifeFor);
        _actions.AddAction(ent, ref ent.Comp.Action, Button);
        _popup.PopupEntity(Loc.GetString(kind == WGPsionicLastChance.Shield ? "wg-psionics-last-chance-shield" : "wg-psionics-last-chance-life",
            ("target", target)), ent, ent, PopupType.LargeCaution);
    }

    private void OnPressed(Entity<WGPsionicLastChanceComponent> ent, ref WGPsionicLastChanceActionEvent args)
    {
        if (!args.Handled)
            args.Handled = Take(ent);
    }

    /// <summary>Spends the opening on the one person it is for.</summary>
    public bool Take(Entity<WGPsionicLastChanceComponent> ent)
    {
        if (ent.Comp.Target is not { } target || !TryComp<WGPsionComponent>(ent, out var psion))
            return false;

        if (_bodies.CannotAct(ent))
        {
            if (_bodies.IsCarried(ent))
                _popup.PopupEntity(Loc.GetString("wg-psionics-refuse-carried"), ent, ent);

            return false;
        }

        if (ent.Comp.Kind == WGPsionicLastChance.Life)
        {
            // The words that follow can still be answered with a no, so the opening is only over once they are read.
            if (!_trade.Begin((ent, psion), target, true))
                return false;

            End(ent);
            return true;
        }

        if (ent.Comp.Kind != WGPsionicLastChance.Shield || TerminatingOrDeleted(target) || _bodies.IsDead(target)
            || !_transform.InRange(ent.Owner, target, Reach + 2f))
        {
            Pass(ent);
            return false;
        }

        _stasis.RaiseBarrier(target, psion.Colour, BarrierFor, BarrierAmount, BarrierRadius);
        _psionics.Tell(_transform.GetMapCoordinates(ent), 7f, 0.6f, psion.Colour, WGPsionicTellKind.Capstone);
        _popup.PopupEntity(Loc.GetString("wg-psionics-last-chance-shielded"), target, target, PopupType.Medium);
        End(ent);
        _psionics.Overreach((ent, psion));
        return true;
    }

    /// <summary>Nobody took it.</summary>
    private void Pass(Entity<WGPsionicLastChanceComponent> ent)
    {
        End(ent);
        _popup.PopupEntity(Loc.GetString("wg-psionics-last-chance-gone"), ent, ent);
    }

    /// <summary>Takes the button away. The component stays: there is no other roll in this burnout.</summary>
    private void End(Entity<WGPsionicLastChanceComponent> ent)
    {
        ent.Comp.Kind = WGPsionicLastChance.None;
        ent.Comp.Target = null;
        if (ent.Comp.Action is { } action)
            _actions.RemoveAction(ent.Owner, action);

        ent.Comp.Action = null;
    }

    private void OnShutdown(Entity<WGPsionicLastChanceComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            End(ent);
    }
}
