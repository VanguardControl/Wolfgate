using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Systems;
using Content.Server.Atmos.Rotting;
using Content.Server.EUI;
using Content.Shared._Onyx.Body.Systems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Traits.Assorted;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Psionics.Strain;

/// <summary>
/// A life for a life. An Esper beside somebody who has died can offer theirs. The dead are asked first, then the Esper once
/// more, and then both happen together: one wakes and the other dies. If anything changes before that, nobody does either.
/// </summary>
public sealed partial class WGPsionicLifeTradeSystem : EntitySystem
{
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private OrganHealthSystem _organs = default!;
    [Dependency] private RejuvenateSystem _rejuvenate = default!;
    [Dependency] private RottingSystem _rotting = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WolfmedLifeSystem _life = default!;

    /// <summary>How near the two have to stay.</summary>
    private const float Beside = 2f;

    /// <summary>How long either of them has to answer.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5);
    private static readonly SpriteSpecifier Icon = new SpriteSpecifier.Rsi(new ResPath("/Textures/_WG/Psionics/Interface/powers.rsi"), "hold");

    private readonly Dictionary<EntityUid, Offer> _trades = new();
    private TimeSpan _nextLook;

    /// <summary>One offer: for whom, and whose answer it is waiting for.</summary>
    private sealed class Offer(EntityUid dead, bool lastChance)
    {
        public readonly EntityUid Dead = dead;
        public readonly bool LastChance = lastChance;
        public TimeSpan Until;
        public Action? Withdraw;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionComponent, GetVerbsEvent<InnateVerb>>(OnVerbs);
    }

    /// <summary>Whether an Esper is far enough along to do it at all.</summary>
    public bool Knows(WGPsionComponent psion)
    {
        return psion.Rank >= _cfg.GetCVar(WGPsionicsCVars.TradeLevel);
    }

    /// <summary>Whether this Esper is waiting on an answer, their own or somebody else's.</summary>
    public bool Offering(EntityUid esper)
    {
        return _trades.ContainsKey(esper);
    }

    private void OnVerbs(Entity<WGPsionComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var dead = args.Target;
        if (!args.CanInteract || !args.CanAccess || dead == ent.Owner || !Knows(ent.Comp) || !_bodies.IsDead(dead)
            || !_mind.TryGetMind(dead, out _, out _))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-psionics-trade-verb"),
            Message = Loc.GetString("wg-psionics-trade-verb-message"),
            Icon = Icon,
            Priority = -5,
            Act = () => Begin(ent, dead),
        });
    }

    /// <summary>
    /// Offers a life. The dead are asked first. False, with a word to the Esper, if there is nothing to offer or nobody to
    /// offer it to. <paramref name="lastChance"/> is for somebody burnt out, who otherwise couldn't.
    /// </summary>
    public bool Begin(Entity<WGPsionComponent> esper, EntityUid dead, bool lastChance = false)
    {
        if (_trades.ContainsKey(esper))
            return false;

        if (Refusal(esper, dead, lastChance) is { } refusal)
            return Refuse(esper, refusal);

        // Two people can't both die for the same one.
        if (_trades.Values.Any(other => other.Dead == dead) || !Somebody(dead, out var session))
            return Refuse(esper, "wg-psionics-trade-nobody");

        var trade = new Offer(dead, lastChance);
        var ask = new WolfmedChoiceEui(new WolfmedChoiceEuiState(
            Loc.GetString("wg-psionics-trade-ask-title"),
            Loc.GetString("wg-psionics-trade-ask", ("name", Identity.Name(esper, EntityManager))),
            Loc.GetString("wg-psionics-trade-ask-yes"),
            Loc.GetString("wg-psionics-trade-ask-no")), accepted => Agreed(esper, trade, accepted));
        Wait(esper, trade, ask.Withdraw);
        _eui.OpenEui(ask, session);
        _popup.PopupEntity(Loc.GetString("wg-psionics-trade-asking"), esper, esper, PopupType.Medium);
        return true;
    }

    /// <summary>The dead have answered. A yes puts the last question to the Esper.</summary>
    private void Agreed(Entity<WGPsionComponent> esper, Offer trade, bool accepted)
    {
        if (!_trades.Remove(esper, out _) || TerminatingOrDeleted(esper))
            return;

        if (!accepted)
        {
            Refuse(esper, "wg-psionics-trade-declined");
            return;
        }

        if (Refusal(esper, trade.Dead, trade.LastChance) is { } refusal)
        {
            Refuse(esper, refusal);
            return;
        }

        if (!TryComp<ActorComponent>(esper, out var actor))
            return;

        var last = new WGPsionicTradeEui(Identity.Name(trade.Dead, EntityManager), sure => Decided(esper, trade, sure));
        Wait(esper, trade, last.Withdraw);
        _eui.OpenEui(last, actor.PlayerSession);
    }

    /// <summary>The Esper has answered. Everything is looked at once more before a yes costs anybody anything.</summary>
    private void Decided(Entity<WGPsionComponent> esper, Offer trade, bool sure)
    {
        if (!_trades.Remove(esper, out _) || TerminatingOrDeleted(esper))
            return;

        if (!sure)
        {
            Refuse(esper, "wg-psionics-trade-kept");
            return;
        }

        var refusal = Refusal(esper, trade.Dead, trade.LastChance);
        if (refusal == null && !Somebody(trade.Dead, out _))
            refusal = "wg-psionics-trade-nobody";

        if (refusal != null || !Trade(esper, trade.Dead))
            Refuse(esper, refusal ?? "wg-psionics-trade-gone");
    }

    /// <summary>One wakes and the other dies. If the first can't be woken after all, the second loses nothing.</summary>
    public bool Trade(Entity<WGPsionComponent> esper, EntityUid dead)
    {
        _rejuvenate.PerformRejuvenate(dead);
        if (_bodies.IsDead(dead))
            return false;

        if (_mind.TryGetMind(dead, out var mindId, out var mind) && mind.VisitingEntity != null)
            _mind.UnVisit(mindId, mind);

        _psionics.Tell(_transform.GetMapCoordinates(esper), _cfg.GetCVar(WGPsionicsCVars.TellCapstoneRadius), 1.5f, esper.Comp.Colour,
            WGPsionicTellKind.Capstone);
        _psionics.Shimmer(Transform(esper).Coordinates, esper.Comp.Colour, 1.4f, 1.2f);
        _psionics.Shimmer(Transform(dead).Coordinates, esper.Comp.Colour, 1.4f, 1.8f);
        _popup.PopupEntity(Loc.GetString("wg-psionics-trade-done",
                ("esper", Identity.Entity(esper, EntityManager)), ("target", Identity.Entity(dead, EntityManager))),
            dead, Filter.Pvs(dead, entityManager: EntityManager), true, PopupType.LargeCaution);
        _adminLog.Add(LogType.WGPsionics, LogImpact.High, $"{ToPrettyString(esper):player} gave their life for {ToPrettyString(dead):player}, who is alive again");

        // Nothing is left in the brain, so no shock starts this body again. Whoever they are can still be cloned.
        var gone = EnsureComp<UnrevivableComponent>(esper);
        gone.ReasonMessage = "wg-psionics-trade-unrevivable";
        Dirty(esper, gone);
        if (_life.GetBrainOrgan(esper) is { } brain)
            _organs.SetHealth(brain, FixedPoint2.Zero);

        if (!_bodies.IsDead(esper))
            _mobState.ChangeMobState(esper, MobState.Dead, origin: esper);

        return true;
    }

    /// <summary>Why an Esper can't give this person their life right now, or null if they can.</summary>
    private string? Refusal(Entity<WGPsionComponent> esper, EntityUid dead, bool lastChance)
    {
        var psion = esper.Comp;
        if (!_cfg.GetCVar(WGPsionicsCVars.Enabled) || !Knows(psion))
            return "wg-psionics-refuse-off";

        if (psion.Chrome)
            return "wg-psionics-refuse-chrome";

        if (WGPsionicsSystem.Stilled(psion, _timing.CurTime))
            return "wg-psionics-refuse-stilled";

        if (psion.BurnoutRemaining > 0f && !lastChance)
            return "wg-psionics-burnout";

        if (_bodies.IsCarried(esper))
            return "wg-psionics-refuse-carried";

        if (TerminatingOrDeleted(dead) || _bodies.CannotAct(esper))
            return "wg-psionics-nothing-to-hold";

        if (!_bodies.IsDead(dead))
            return "wg-psionics-trade-alive";

        if (_bodies.IsSynthetic(dead))
            return "wg-psionics-refuse-synthetic";

        if (!_transform.InRange(esper.Owner, dead, Beside))
            return "wg-psionics-trade-far";

        return HasComp<UnrevivableComponent>(dead) || _rotting.IsRotten(dead) || !_life.HasBrain(dead)
            ? "wg-psionics-trade-gone"
            : null;
    }

    /// <summary>The player whose body this was, if they are still here to be asked.</summary>
    private bool Somebody(EntityUid dead, [NotNullWhen(true)] out ICommonSession? session)
    {
        session = null;
        return _mind.TryGetMind(dead, out _, out var mind) && mind.UserId is { } user && _player.TryGetSessionById(user, out session);
    }

    private void Wait(EntityUid esper, Offer trade, Action withdraw)
    {
        trade.Until = _timing.CurTime + Patience;
        trade.Withdraw = withdraw;
        _trades[esper] = trade;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_trades.Count == 0 || _timing.CurTime < _nextLook)
            return;

        _nextLook = _timing.CurTime + LookEvery;
        foreach (var (esper, trade) in _trades.ToArray())
        {
            string? why = null;
            if (!TryComp<WGPsionComponent>(esper, out var psion))
                why = string.Empty;
            else if (Refusal((esper, psion), trade.Dead, trade.LastChance) is { } refusal)
                why = refusal;
            else if (_timing.CurTime >= trade.Until)
                why = "wg-psionics-trade-late";

            if (why == null)
                continue;

            _trades.Remove(esper);
            trade.Withdraw?.Invoke();
            if (why.Length > 0)
                Refuse(esper, why);
        }
    }

    private bool Refuse(EntityUid esper, string message)
    {
        _popup.PopupEntity(Loc.GetString(message), esper, esper, PopupType.MediumCaution);
        return false;
    }
}
