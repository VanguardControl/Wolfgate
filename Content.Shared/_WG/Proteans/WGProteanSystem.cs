using Content.Shared._Common.Consent;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Tools;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.RMCCore.Stun;
using Content.Shared.Bed.Sleep;
using Content.Shared.Clothing.Components;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Strip.Components;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using StatusEffectsSystem = Content.Shared.StatusEffectNew.StatusEffectsSystem;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// A Protean's body rules, run on both sides so the client predicts them: no surgery, no hardsuits, hurt lines on
/// examine, an EMP-proof seed and the slowdown of running thin. Nanomass itself is server-side, in
/// <c>WGNanomassSystem</c>.
/// </summary>
public sealed partial class WGProteanSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedConsentSystem _consent = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private TagSystem _tags = default!;

    public static readonly ProtoId<SpeciesPrototype> Species = "WGProtean";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGProteanComponent, IsEquippingAttemptEvent>(OnEquipAttempt);
        SubscribeLocalEvent<WGProteanComponent, GetVerbsEvent<InteractionVerb>>(OnInteractionVerbs);
        SubscribeLocalEvent<WGProteanComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGProteanAwayComponent, ExaminedEvent>(OnAwayExamined);
        SubscribeLocalEvent<WGProteanSeedComponent, EmpAttemptEvent>(OnSeedEmpAttempt);
        SubscribeLocalEvent<WGProteanDormantComponent, BeforeDamageChangedEvent>(OnDormantDamage);
        SubscribeLocalEvent<WGProteanDormantComponent, InteractionAttemptEvent>(OnDormantInteract);
        SubscribeLocalEvent<WGProteanDormantComponent, AttackAttemptEvent>(OnDormantAttack);
        SubscribeLocalEvent<WGProteanDormantComponent, GetCharactedDeadIcEvent>(OnDormantDeadIc);
        SubscribeLocalEvent<WGProteanHarnessComponent, BeingUnequippedAttemptEvent>(OnHarnessUnequip);
        SubscribeLocalEvent<WGProteanHarnessComponent, BeforeItemStrippedEvent>(OnHarnessStripTime);
        SubscribeLocalEvent<WGProteanHarnessComponent, ModSuitSealedUnequipEvent>(OnSealedUnequip);
        SubscribeLocalEvent<WGProteanAssistComponent, InteractionAttemptEvent>(OnAssistInteract);
        SubscribeLocalEvent<WGProteanAssistComponent, AttackAttemptEvent>(OnAssistAttack);
        SubscribeLocalEvent<WGProteanAssistComponent, ThrowAttemptEvent>(OnAssistThrow);
        SubscribeLocalEvent<WGProteanWeaveComponent, BeingUnequippedAttemptEvent>(OnWeaveUnequip);
        SubscribeLocalEvent<WGProteanSearcherComponent, AccessibleOverrideEvent>(OnSearcherAccessible);
        SubscribeLocalEvent<WGNanomassComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<WGNanomassComponent, AfterAutoHandleStateEvent>(OnNanomassState);
    }

    /// <summary>Every surgery and the scalpel's verb need the body to be a surgery target; a Protean isn't one.</summary>
    private void OnMapInit(Entity<WGProteanComponent> ent, ref MapInitEvent args)
    {
        RemComp<SurgeryTargetComponent>(ent);
    }

    /// <summary>
    /// Refuses a hardsuit piece with <see cref="WGProteanComponent.HardsuitRefuse"/>. Forced equips (job loadouts)
    /// never raise this event, so the server's harness system takes those pieces off after the harness grows.
    /// </summary>
    private void OnEquipAttempt(Entity<WGProteanComponent> ent, ref IsEquippingAttemptEvent args)
    {
        // Also raised on the one dressing someone else.
        if (args.Cancelled || args.EquipTarget != ent.Owner || !IsHardsuitPiece(ent, args.Equipment))
            return;

        args.Reason = ent.Comp.HardsuitRefuse;
        args.Cancel();
    }

    /// <summary>A hardsuit, or a helmet or other piece attached to one.</summary>
    public bool IsHardsuitPiece(Entity<WGProteanComponent> ent, EntityUid item)
    {
        if (_tags.HasTag(item, ent.Comp.HardsuitTag))
            return true;

        return TryComp(item, out AttachedClothingComponent? attached)
               && Exists(attached.AttachedUid)
               && _tags.HasTag(attached.AttachedUid, ent.Comp.HardsuitTag);
    }

    /// <summary>A surgical tool on a Protean offers the usual verb, which finds nothing to cut.</summary>
    private void OnInteractionVerbs(Entity<WGProteanComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Using is not { } tool || !HasComp<SurgeryToolComponent>(tool))
            return;

        var user = args.User;
        var target = ent.Owner;
        var message = ent.Comp.SurgeryRefuse;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("surgery-verb-text"),
            Message = Loc.GetString("surgery-verb-message"),
            Icon = new SpriteSpecifier.Rsi(new ResPath("/Textures/Objects/Specific/Medical/Surgery/scalpel.rsi"), "scalpel"),
            Act = () => _popup.PopupClient(Loc.GetString(message), target, user),
        });
    }

    /// <summary>How loosely the body holds its shape, by the damage it carries.</summary>
    private void OnExamined(Entity<WGProteanComponent> ent, ref ExaminedEvent args)
    {
        if (!TryComp(ent, out DamageableComponent? damageable))
            return;

        var damage = damageable.TotalDamage.Float();
        LocId? line = damage >= ent.Comp.HurtHeavy ? "wg-protean-examine-hurt-heavy"
            : damage >= ent.Comp.HurtMedium ? "wg-protean-examine-hurt-medium"
            : damage >= ent.Comp.HurtLight ? "wg-protean-examine-hurt-light"
            : null;
        if (line is { } shown)
            args.PushMarkup(Loc.GetString(shown));

        if (!args.IsInDetailsRange || args.Examiner == ent.Owner)
            return;

        args.PushMarkup(Loc.GetString("wg-protean-examine-feed"));
        if (line != null)
            args.PushMarkup(Loc.GetString("wg-protean-examine-treat"));
    }

    /// <summary>A body whose player is focused on its sludge pet.</summary>
    private void OnAwayExamined(Entity<WGProteanAwayComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-protean-pet-away-examine"));
    }

    /// <summary>The seed's battery would otherwise lose a pulse's whole drain; the body's EMP handler burns mass instead.</summary>
    private void OnSeedEmpAttempt(Entity<WGProteanSeedComponent> ent, ref EmpAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnRefreshSpeed(Entity<WGNanomassComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Thin)
            args.ModifySpeed(ent.Comp.ThinSpeed, ent.Comp.ThinSpeed);

        foreach (var trace in _status.EnumerateStatusEffects<WGProteanTraceComponent>(ent.Owner))
        {
            args.ModifySpeed(trace.Comp2.Speed, trace.Comp2.Speed);
        }
    }

    /// <summary>
    /// Nobody takes a harness off its own Protean. A bound one's host has to tear it free, and anyone else can only take
    /// it off a host who can't refuse.
    /// </summary>
    private void OnHarnessUnequip(Entity<WGProteanHarnessComponent> ent, ref BeingUnequippedAttemptEvent args)
    {
        if (ent.Comp.Moving)
            return;

        if (ent.Comp.Protean == args.UnEquipTarget)
            args.Reason = args.Unequipee == args.UnEquipTarget ? "wg-protean-rig-strip" : "wg-protean-rig-strip-search";
        else if (!ent.Comp.Bound || ent.Comp.Host != args.UnEquipTarget || CanPryOff(ent, args.Unequipee, args.UnEquipTarget))
            return;
        else if (args.Unequipee != args.UnEquipTarget)
            args.Reason = "wg-protean-bound-others";
        else
            args.Reason = ent.Comp.Protean is { } protean && HoldsFast(args.UnEquipTarget, protean)
                ? "wg-protean-bound-host-fast"
                : "wg-protean-bound-host";

        args.Cancel();
    }

    /// <summary>
    /// Taking a bound Protean off someone else, or any off a host who can't refuse, takes as long as tearing one free.
    /// </summary>
    private void OnHarnessStripTime(Entity<WGProteanHarnessComponent> ent, ref BeforeItemStrippedEvent args)
    {
        if (ent.Comp.Host is { } host && Ridden(ent) && (ent.Comp.Bound || !CanRefuse(host))
            && TryComp(ent.Comp.Protean, out WGProteanWearableComponent? wearable))
        {
            // A critical or dead host strips two or three times as fast; that comes after this, so it is made up for here.
            var target = new BeforeGettingStrippedEvent(wearable.TearTime);
            RaiseLocalEvent(host, ref target);
            var haste = target.Time > TimeSpan.Zero ? wearable.TearTime / target.Time : 1.0;
            args.Additive += wearable.TearTime * haste - args.Time;
        }
    }

    /// <summary>
    /// A Protean taken off a host who can't refuse comes off with the suit still on: it could switch the suit back on
    /// whenever someone switched it off.
    /// </summary>
    private void OnSealedUnequip(Entity<WGProteanHarnessComponent> ent, ref ModSuitSealedUnequipEvent args)
    {
        args.Allowed |= Ridden(ent) && CanPryOff(ent, args.User, args.Wearer);
    }

    /// <summary>Whether a Protean rides its host in this harness; a bonded one is only carried in its own.</summary>
    private bool Ridden(Entity<WGProteanHarnessComponent> ent)
    {
        return ent.Comp.Protean is { } protean && HasComp<WGProteanWornComponent>(protean);
    }

    private bool CanPryOff(Entity<WGProteanHarnessComponent> ent, EntityUid user, EntityUid wearer)
    {
        return ent.Comp.Host == wearer && user != wearer && !CanRefuse(wearer);
    }

    /// <summary>Whether someone is up and free enough to say no to a thing done to them: not cuffed, asleep, knocked out or down.</summary>
    public bool CanRefuse(EntityUid uid)
    {
        return _mobState.IsAlive(uid)
            && !HasComp<SleepingComponent>(uid)
            && !HasComp<RMCUnconsciousComponent>(uid)
            && !(TryComp(uid, out CuffableComponent? cuffable) && _cuffs.IsCuffed((uid, cuffable)));
    }

    /// <summary>Whether a host's consent toggle keeps them from tearing this Protean free once it is bound.</summary>
    public bool HoldsFast(EntityUid host, EntityUid protean)
    {
        return TryComp(protean, out WGProteanWearableComponent? wearable) && _consent.HasConsent(host, wearable.BindingConsent);
    }

    /// <summary>The movement assist holds the host's hands still: no using, striking, shooting or throwing.</summary>
    private void OnAssistInteract(Entity<WGProteanAssistComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnAssistAttack(Entity<WGProteanAssistComponent> ent, ref AttackAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnAssistThrow(Entity<WGProteanAssistComponent> ent, ref ThrowAttemptEvent args)
    {
        args.Cancel();
    }

    /// <summary>A searched harness is in reach while its Protean is.</summary>
    private void OnSearcherAccessible(Entity<WGProteanSearcherComponent> ent, ref AccessibleOverrideEvent args)
    {
        if (args.Handled || args.Target != ent.Comp.Harness || !_interaction.CanAccessEquipment(ent, args.Target))
            return;

        args.Handled = true;
        args.Accessible = true;
    }

    private void OnWeaveUnequip(Entity<WGProteanWeaveComponent> ent, ref BeingUnequippedAttemptEvent args)
    {
        args.Reason = "wg-protean-rig-strip";
        args.Cancel();
    }

    /// <summary>Nothing reaches a Protean inside its seed.</summary>
    private void OnDormantDamage(Entity<WGProteanDormantComponent> ent, ref BeforeDamageChangedEvent args)
    {
        args.Cancelled = true;
    }

    private void OnDormantInteract(Entity<WGProteanDormantComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnDormantAttack(Entity<WGProteanDormantComponent> ent, ref AttackAttemptEvent args)
    {
        args.Cancel();
    }

    /// <summary>A Protean never dies, so collapsing into its seed is what counts as killed for objectives. Folding down isn't.</summary>
    private void OnDormantDeadIc(Entity<WGProteanDormantComponent> ent, ref GetCharactedDeadIcEvent args)
    {
        if (!HasComp<WGProteanFoldedComponent>(ent))
            args.Dead = true;
    }

    /// <summary>How large a Protean of this mass is drawn: smaller below 60, down to 88% at 5, and swollen above 90, up to 104%.</summary>
    public static float SizeAt(float mass)
    {
        return mass < 60f
            ? MathHelper.Lerp(0.88f, 1f, Math.Clamp((mass - 5f) / 55f, 0f, 1f))
            : MathHelper.Lerp(1f, 1.04f, Math.Clamp((mass - 90f) / 10f, 0f, 1f));
    }

    /// <summary>The client refreshes its predicted speed when the server's <see cref="WGNanomassComponent.Thin"/> arrives.</summary>
    private void OnNanomassState(Entity<WGNanomassComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _speed.RefreshMovementSpeedModifiers(ent);
    }
}
