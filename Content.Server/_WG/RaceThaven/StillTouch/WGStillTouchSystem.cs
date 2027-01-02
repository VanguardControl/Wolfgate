using System.Linq;
using Content.Server._WG.PlayerAsk;
using Content.Server.Administration.Logs;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceThaven;
using Content.Shared.Body.Systems;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Traits.Assorted;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceThaven.StillTouch;

/// <summary>
/// Holds a willing patient still and quiets their pain for two minutes. It fills up what painkillers and rallying leave open
/// and never adds to them, so the patient is no better off than with the stronger of the two.
/// </summary>
public sealed partial class WGStillTouchSystem : EntitySystem
{
    /// <summary>The key the relief is held under.</summary>
    private const string PainKey = "WGStillTouch";

    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PainSystem _pain = default!;
    [Dependency] private SharedBodySystem _bodies = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGThavenBodySystem _body = default!;

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    /// <summary>How fast the relief is gone once something else holds the pain back. It is topped up every second until then.</summary>
    private static readonly TimeSpan Fade = TimeSpan.FromSeconds(5);

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/brain.svg.192dpi.png"));

    /// <summary>When each player can be calmed again.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _again = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<WGStillTouchComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGStillTouchComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGStillTouchComponent, DoAfterAttemptEvent<WGStillTouchDoAfterEvent>>(OnHoldAttempt);
        SubscribeLocalEvent<WGStillTouchComponent, WGStillTouchDoAfterEvent>(OnHeld);
        SubscribeLocalEvent<WGStillTouchedComponent, RejuvenateEvent>(OnRejuvenate);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _again.Clear();
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGStillTouchedComponent>();
        while (query.MoveNext(out var uid, out var touched))
        {
            if (now < touched.NextUpdate)
                continue;

            touched.NextUpdate = now + Second;
            if (now >= touched.Again)
            {
                RemCompDeferred<WGStillTouchedComponent>(uid);
            }
            else if (touched.Faded)
            {
                continue;
            }
            else if (now >= touched.Until || _mobState.IsDead(uid))
            {
                touched.Faded = true;
                _popup.PopupEntity(Loc.GetString("wg-thaven-touch-faded"), uid, uid);
            }
            else
            {
                Hold((uid, touched), now);
            }
        }
    }

    /// <summary>Tops all relief together up to what is left of the touch. Whatever else holds the pain back counts first.</summary>
    private void Hold(Entity<WGStillTouchedComponent> patient, TimeSpan now)
    {
        if (!TryComp<PainComponent>(patient, out var pain))
            return;

        var left = patient.Comp.Relief * (float) ((patient.Comp.Until - now) / patient.Comp.Duration);
        var missing = FixedPoint2.New(left) - pain.Suppression;
        if (missing > FixedPoint2.Zero)
            _pain.SuppressPain((patient.Owner, pain), PainKey, missing, Fade);
    }

    private void OnRejuvenate(Entity<WGStillTouchedComponent> ent, ref RejuvenateEvent args)
    {
        if (TryComp<ActorComponent>(ent, out var actor))
            _again.Remove(actor.PlayerSession.UserId);

        RemCompDeferred<WGStillTouchedComponent>(ent);
    }

    #region Asking

    private void OnGetVerbs(Entity<WGStillTouchComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User || !HasComp<HumanoidAppearanceComponent>(args.Target)
            || !_mobState.IsAlive(args.Target))
            return;

        var patient = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-thaven-touch-verb"),
            Message = Loc.GetString("wg-thaven-touch-verb-message"),
            Icon = Icon,
            Act = () => TryOffer(ent, patient),
        });
    }

    /// <summary>Asks someone whether they want to be held still.</summary>
    public bool TryOffer(Entity<WGStillTouchComponent> ent, EntityUid patient)
    {
        if (!_body.CanAct(ent))
            return false;

        var person = ("person", (object) Identity.Entity(patient, EntityManager));
        if (Refusal(ent, patient) is { } refusal)
        {
            _body.Tell(ent, refusal, person);
            return false;
        }

        if (!_ask.TryAsk(ent, patient, ent.Comp.Alert, ent.Comp.AskTime))
        {
            _body.Tell(ent, "wg-thaven-touch-asked", person);
            return false;
        }

        _body.Tell(ent, "wg-thaven-touch-offered", person);
        _popup.PopupEntity(Loc.GetString("wg-thaven-touch-offer", ("thaven", Identity.Entity(ent, EntityManager))), ent, patient);
        return true;
    }

    private void OnAccepted(Entity<WGStillTouchComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.Alert)
            return;

        var patient = args.Asked;
        var person = ("person", (object) Identity.Entity(patient, EntityManager));
        var refusal = Refusal(ent, patient) ?? (FeelsPain(patient) ? null : "wg-thaven-touch-no-pain");
        if (refusal != null || !_body.CanAct(ent) || !StartHolding(ent, patient))
        {
            if (refusal != null)
                _body.Tell(ent, refusal, person);
            _body.Tell(patient, "wg-thaven-touch-missed");
            return;
        }

        _popup.PopupEntity(Loc.GetString("wg-thaven-touch-start", ("thaven", Identity.Entity(ent, EntityManager)), person), ent);
    }

    private bool StartHolding(Entity<WGStillTouchComponent> ent, EntityUid patient)
    {
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.HoldTime, new WGStillTouchDoAfterEvent(), ent, patient)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            DistanceThreshold = ent.Comp.Range,
            AttemptFrequency = AttemptFrequency.EveryTick,
            MultiplyDelay = false,
        });
    }

    /// <summary>Why these two can't do this now, or null.</summary>
    private string? Refusal(Entity<WGStillTouchComponent> ent, EntityUid patient)
    {
        if (_combat.IsInCombatMode(ent.Owner) || _combat.IsInCombatMode(patient))
            return "wg-thaven-touch-combat";

        if (_hands.EnumerateHeld(ent.Owner).Any() || _inventory.TryGetSlotEntity(ent, "gloves", out _))
            return "wg-thaven-touch-hands";

        if (!_mobState.IsAlive(patient) || !_interaction.InRangeUnobstructed(ent.Owner, patient, ent.Comp.Range))
            return "wg-thaven-touch-far";

        if (TryComp<ActorComponent>(patient, out var actor) && _again.TryGetValue(actor.PlayerSession.UserId, out var again)
            && _timing.CurTime < again)
            return "wg-thaven-touch-wait";

        // It must not knock them out.
        if (TryComp<StaminaComponent>(ent, out var stamina)
            && _stamina.GetStaminaDamage(ent, stamina) + ent.Comp.Stamina >= stamina.CritThreshold)
            return "wg-thaven-touch-tired";

        return null;
    }

    /// <summary>Whether any part of the body hurts. A machine's parts can too.</summary>
    private bool FeelsPain(EntityUid uid)
    {
        return HasComp<PainComponent>(uid) && !HasComp<PainNumbnessComponent>(uid)
               && _bodies.GetBodyChildren(uid).Any(part => HasComp<PainComponent>(part.Id));
    }

    #endregion

    private void OnHoldAttempt(Entity<WGStillTouchComponent> ent, ref DoAfterAttemptEvent<WGStillTouchDoAfterEvent> args)
    {
        if (args.DoAfter.Args.Target is not { } patient || Refusal(ent, patient) != null)
            args.Cancel();
    }

    private void OnHeld(Entity<WGStillTouchComponent> ent, ref WGStillTouchDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } patient || !TryComp<ActorComponent>(patient, out var actor))
            return;

        args.Handled = true;
        var now = _timing.CurTime;
        _again[actor.PlayerSession.UserId] = now + ent.Comp.Wait;
        _stamina.TakeStaminaDamage(ent, ent.Comp.Stamina);

        var touched = EnsureComp<WGStillTouchedComponent>(patient);
        touched.Relief = ent.Comp.Relief;
        touched.Duration = ent.Comp.Duration;
        touched.Until = now + ent.Comp.Duration;
        touched.Again = now + ent.Comp.Wait;
        touched.Faded = false;
        touched.NextUpdate = now + Second;
        Hold((patient, touched), now);

        _body.Tell(patient, "wg-thaven-touch-calm");
        _body.Tell(ent, "wg-thaven-touch-done", ("person", Identity.Entity(patient, EntityManager)));
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):actor} calmed the pain of {ToPrettyString(patient):target}");
    }
}
