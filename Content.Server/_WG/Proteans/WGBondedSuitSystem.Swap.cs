using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Clothing;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Popups;
using Content.Shared.Preferences;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Changing a bonded harness's plates in the round: its buyer, wearing it with the suit off and its plates in, picks
/// another plate they own that their job could have brought it in.
/// </summary>
public sealed partial class WGBondedSuitSystem
{
    private static readonly VerbCategory SwapCategory = new("wg-bonded-suit-swap-category", "/Textures/Interface/VerbIcons/outfit.svg.192dpi.png");

    private void InitializeSwap()
    {
        SubscribeLocalEvent<WGBondedSuitOwnerComponent, GetVerbsEvent<Verb>>(OnSwapVerbs);
        SubscribeLocalEvent<WGBondedSuitOwnerComponent, WGBondedSuitSwapDoAfterEvent>(OnSwapDoAfter);
    }

    private void OnSwapVerbs(Entity<WGBondedSuitOwnerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var user = args.User;
        foreach (var plate in SwapPlates(ent, user))
        {
            var refusal = SwapRefusal(ent, plate);
            args.Verbs.Add(new Verb
            {
                Category = SwapCategory,
                Text = PlateName(plate),
                Disabled = refusal != null,
                Message = refusal is { } reason ? Loc.GetString(reason) : null,
                Act = () => StartSwap(ent, user, plate),
            });
        }
    }

    /// <summary>
    /// The plates a wearer may change a harness to: none unless the purchase is theirs, else those they own that their
    /// job could have brought it in, but the one it wears.
    /// </summary>
    internal List<ProtoId<ModPatternPrototype>> SwapPlates(Entity<WGBondedSuitOwnerComponent> ent, EntityUid user)
    {
        if (ent.Comp.Buyer is not { } owner
            || !_played.TryGetValue(owner.User, out var played)
            || played.Owner != owner
            || played.Body != user
            || played.Job is not { } job
            || !TryComp(ent, out ModSuitComponent? suit)
            || suit.Wearer != user
            || !_proto.TryIndex(WGBondedSuitRules.Shop, out var shop)
            || _preferences.GetPreferencesOrNull(owner.User)?.Characters.GetValueOrDefault(owner.Slot) is not HumanoidCharacterProfile profile)
            return new List<ProtoId<ModPatternPrototype>>();

        _players.TryGetSessionById(owner.User, out var session);
        var plates = WGBondedSuitRules.RolePlates(profile, LoadoutSystem.GetJobPrototype(job), session, shop, _dependencies);
        plates.Remove(suit.Pattern ?? shop.Standard);
        return plates;
    }

    /// <summary>Why the plates can't change right now, or null when they can.</summary>
    private LocId? SwapRefusal(Entity<WGBondedSuitOwnerComponent> ent, ProtoId<ModPatternPrototype> plate)
    {
        if (TryComp(ent, out WGProteanHarnessComponent? harness) && HasComp<WGProteanDormantComponent>(harness.Protean))
            return "wg-bonded-suit-swap-collapsed";

        return !TryComp(ent, out ModSuitComponent? suit) || _modSuit.CanReplate((ent, suit), plate) != ModReplateRefusal.None
            ? "wg-bonded-suit-swap-busy"
            : null;
    }

    /// <summary>Starts changing the plates, over <see cref="WGProteanBondedHarnessComponent.SwapTime"/>.</summary>
    internal bool StartSwap(Entity<WGBondedSuitOwnerComponent> ent, EntityUid user, ProtoId<ModPatternPrototype> plate)
    {
        if (!TryComp(ent, out WGProteanBondedHarnessComponent? bonded) || !SwapPlates(ent, user).Contains(plate))
            return false;

        if (SwapRefusal(ent, plate) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), user, user);
            return false;
        }

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, bonded.SwapTime, new WGBondedSuitSwapDoAfterEvent(plate), ent, target: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnSwapDoAfter(Entity<WGBondedSuitOwnerComponent> ent, ref WGBondedSuitSwapDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        TrySwap(ent, args.User, args.Pattern);
    }

    /// <summary>Changes the plates, if the wearer still may.</summary>
    internal bool TrySwap(Entity<WGBondedSuitOwnerComponent> ent, EntityUid user, ProtoId<ModPatternPrototype> plate)
    {
        if (!SwapPlates(ent, user).Contains(plate))
            return false;

        if (SwapRefusal(ent, plate) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), user, user);
            return false;
        }

        var dropped = new List<EntityUid>();
        if (!_bonded.TrySetPattern(ent, plate, dropped))
            return false;

        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(user):player} changed the plates of bonded harness {ToPrettyString(ent.Owner):harness} to {plate}");
        var done = Loc.GetString("wg-bonded-suit-swap-done", ("plate", PlateName(plate)));
        foreach (var module in dropped)
        {
            done += "\n" + Loc.GetString("wg-protean-module-overflow", ("module", module));
        }

        _popup.PopupEntity(done, user, user);
        return true;
    }

    private string PlateName(ProtoId<ModPatternPrototype> plate)
    {
        return _proto.TryIndex(plate, out var pattern) ? Loc.GetString(pattern.Name) : plate.Id;
    }
}
