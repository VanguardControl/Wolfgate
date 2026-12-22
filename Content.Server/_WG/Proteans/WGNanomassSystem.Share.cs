using Content.Shared._WG.Proteans;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// One Protean giving some of its own mass to another: the receiver takes the mass and digests healing from it as if
/// fed, and a collapsed Protean's seed takes it towards rebuilding its body. The giver always keeps
/// <see cref="WGNanomassComponent.ShareReserve"/> for itself.
/// </summary>
public sealed partial class WGNanomassSystem
{
    private void InitializeShare()
    {
        SubscribeLocalEvent<WGProteanSeedComponent, GetVerbsEvent<InteractionVerb>>(OnSeedShareVerb);
        SubscribeLocalEvent<WGNanomassComponent, WGProteanShareDoAfterEvent>(OnShareDoAfter);
    }

    /// <summary>The Share mass verb another Protean gets on this one, with an empty hand.</summary>
    private void AddShareVerb(Entity<WGNanomassComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.User == ent.Owner || args.Using != null
            || !TryComp(args.User, out WGNanomassComponent? giver))
            return;

        var user = args.User;
        var target = ent.Owner;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-protean-share-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/cutlery.svg.192dpi.png")),
            Act = () => StartShare((user, giver), target, target),
        });
    }

    /// <summary>The same verb on a collapsed Protean's seed, giving to the Protean inside.</summary>
    private void OnSeedShareVerb(Entity<WGProteanSeedComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Using != null
            || !TryComp(args.User, out WGNanomassComponent? giver)
            || Occupant(ent) is not { } occupant)
            return;

        var user = args.User;
        var seed = ent.Owner;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-protean-share-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/cutlery.svg.192dpi.png")),
            Act = () => StartShare((user, giver), occupant, seed),
        });
    }

    /// <summary>The dormant Protean inside a seed, if any.</summary>
    private EntityUid? Occupant(EntityUid seed)
    {
        if (!_container.TryGetContainer(seed, WGProteanSeedComponent.BodyContainer, out var container))
            return null;

        foreach (var contained in container.ContainedEntities)
        {
            if (HasComp<WGProteanDormantComponent>(contained))
                return contained;
        }

        return null;
    }

    /// <summary>How much the giver can pass to the receiver now, or why not.</summary>
    private float ShareableMass(Entity<WGNanomassComponent> giver, EntityUid receiver, out LocId? refusal)
    {
        refusal = null;
        if (GetSeed(receiver) is not { } seed)
        {
            refusal = "wg-protean-share-refuse";
            return 0f;
        }

        var spare = GetMass(giver) - giver.Comp.ShareReserve;
        if (spare <= 0f)
        {
            refusal = "wg-protean-share-too-thin";
            return 0f;
        }

        var room = seed.Comp.MaxCharge - seed.Comp.CurrentCharge;
        if (room <= 0.01f)
        {
            refusal = "wg-protean-share-full";
            return 0f;
        }

        return Math.Min(giver.Comp.ShareAmount, Math.Min(spare, room));
    }

    /// <summary>
    /// Starts sharing mass with <paramref name="receiver"/>, reaching for <paramref name="at"/>: the receiver itself, or
    /// the seed it lies dormant in. Refusals are told at once.
    /// </summary>
    public bool StartShare(Entity<WGNanomassComponent> giver, EntityUid receiver, EntityUid at)
    {
        if (ShareableMass(giver, receiver, out var refusal) <= 0f)
        {
            _popup.PopupEntity(Loc.GetString(refusal ?? "wg-protean-share-refuse"), giver, giver);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, giver, giver.Comp.ShareDelay, new WGProteanShareDoAfterEvent(), giver,
            target: at, used: receiver)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
            DuplicateCondition = DuplicateConditions.SameEvent,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-protean-share-start", ("giver", Identity.Entity(giver, EntityManager))), at,
            Filter.PvsExcept(giver), true);
        return true;
    }

    private void OnShareDoAfter(Entity<WGNanomassComponent> ent, ref WGProteanShareDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } receiver)
            return;

        args.Handled = true;
        TryShare(ent, receiver);
    }

    /// <summary>Moves up to <see cref="WGNanomassComponent.ShareAmount"/> mass from the giver to the receiver now.</summary>
    public bool TryShare(Entity<WGNanomassComponent> giver, EntityUid receiver)
    {
        var amount = ShareableMass(giver, receiver, out var refusal);
        if (amount <= 0f || !TryComp(receiver, out WGNanomassComponent? taker))
        {
            _popup.PopupEntity(Loc.GetString(refusal ?? "wg-protean-share-refuse"), giver, giver);
            return false;
        }

        SpendMass(giver.Owner, amount);
        SetMass((receiver, taker), GetMass(receiver) + amount);

        // A standing Protean digests healing from it as if fed; a seed just puts it towards a new body.
        if (!HasComp<WGProteanDormantComponent>(receiver))
        {
            if (taker.Digesting <= 0f)
                taker.DigestStart = _timing.CurTime;
            taker.Digesting = Math.Min(taker.Digesting + amount * giver.Comp.ShareHealPerMass, taker.DigestMax);
        }

        _popup.PopupEntity(Loc.GetString("wg-protean-share-given", ("amount", (int) MathF.Round(amount))), giver, giver);
        _popup.PopupEntity(Loc.GetString("wg-protean-share-received", ("giver", Identity.Entity(giver, EntityManager))),
            receiver, receiver);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low,
            $"{ToPrettyString(giver.Owner):player} shared {amount:F1} mass with {ToPrettyString(receiver):target}");
        return true;
    }
}
