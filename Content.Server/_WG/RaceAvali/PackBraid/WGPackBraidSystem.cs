using System.Linq;
using Content.Server._WG.Avali.Feathers;
using Content.Server._WG.PlayerAsk;
using Content.Server.Forensics;
using Content.Server.Kitchen.Components;
using Content.Server.Stack;
using Content.Shared._WG.Avali.Feathers;
using Content.Shared._WG.RaceAvali.PackBraid;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Forensics.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Localizations;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceAvali.PackBraid;

/// <summary>
/// Weaves given feathers into a braid. Only a feather its owner preened out themselves counts as given: one torn out in
/// a fight, or taken from someone, never puts a name to anybody.
/// </summary>
public sealed partial class WGPackBraidSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ForensicsSystem _forensics = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    private static readonly EntProtoId Braid = "WGPackBraid";
    private static readonly EntProtoId Feather = "AvaliFeather";

    /// <summary>The stacks that can tie a braid, one piece each time.</summary>
    private static readonly HashSet<string> Ties = new() { "Cloth", "Durathread", "Cotton", "Cable", "CableMV", "CableHV" };

    private static readonly TimeSpan WeaveTime = TimeSpan.FromSeconds(10);
    private const int MinFeathers = 2;
    private const float Reach = 1f;

    private readonly HashSet<Entity<WGGivenFeatherComponent>> _near = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PreenableComponent, WGFeatherPreenedEvent>(OnPreened);
        SubscribeLocalEvent<FeatherComponent, InteractUsingEvent>(OnFeatherUsed);
        SubscribeLocalEvent<FeatherComponent, WGWeaveBraidDoAfterEvent>(OnWoven);
        SubscribeLocalEvent<WGPackBraidComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGPackBraidComponent, InteractUsingEvent>(OnBraidUsed);
        SubscribeLocalEvent<WGPackBraidComponent, WGAddFeatherDoAfterEvent>(OnFeatherAdded);
        SubscribeLocalEvent<WGPackBraidComponent, WGCutBraidDoAfterEvent>(OnCut);
        SubscribeLocalEvent<WGPackBraidComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<WGPackBraidComponent, WGAskAcceptedEvent>(OnPlaceAccepted);
        SubscribeLocalEvent<WGPackBraidComponent, ExaminedEvent>(OnExamined);
    }

    private void OnPreened(Entity<PreenableComponent> ent, ref WGFeatherPreenedEvent args)
    {
        if (args.Preener != ent.Owner)
            return;

        var given = EnsureComp<WGGivenFeatherComponent>(args.Feather);
        given.Name = Identity.Name(ent, EntityManager);
        given.Dna = CompOrNull<DnaComponent>(ent)?.DNA ?? string.Empty;
    }

    private void OnFeatherUsed(Entity<FeatherComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !IsTie(args.Used))
            return;

        args.Handled = true;
        TryStartWeaving(ent, args.User, args.Used);
    }

    /// <summary>Starts weaving a braid from the given feathers around one, and those in hand, with a length of cloth or cable.</summary>
    public bool TryStartWeaving(EntityUid feather, EntityUid user, EntityUid tie)
    {
        if (Gather(feather, user).Count < MinFeathers)
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-too-few"), feather, user);
            return false;
        }

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, WeaveTime, new WGWeaveBraidDoAfterEvent(), feather, target: feather, used: tie)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnWoven(Entity<FeatherComponent> ent, ref WGWeaveBraidDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } tie || !IsTie(tie))
            return;

        args.Handled = true;
        var feathers = Gather(ent, args.User);
        if (feathers.Count < MinFeathers)
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-too-few"), args.User, args.User);
            return;
        }

        if (!_stack.Use(tie, 1))
            return;

        var uid = SpawnAtPosition(Braid, Transform(args.User).Coordinates);
        Entity<WGPackBraidComponent> braid = (uid, Comp<WGPackBraidComponent>(uid));
        foreach (var feather in feathers.Take(braid.Comp.MaxStrands))
        {
            WeaveIn(braid, feather);
        }

        _hands.TryPickupAnyHand(args.User, uid);
        _popup.PopupEntity(Loc.GetString("wg-pack-braid-woven", ("braid", uid)), args.User, args.User);
    }

    /// <summary>One given feather from each owner: the one worked on first, then those in hand, then those in reach.</summary>
    private List<Entity<WGGivenFeatherComponent>> Gather(EntityUid feather, EntityUid user)
    {
        var found = new List<Entity<WGGivenFeatherComponent>>();
        Consider(feather);
        foreach (var held in _hands.EnumerateHeld(user))
        {
            Consider(held);
        }

        _near.Clear();
        _lookup.GetEntitiesInRange(Transform(user).Coordinates, Reach, _near, LookupFlags.Uncontained);
        foreach (var near in _near)
        {
            Consider(near);
        }

        return found;

        void Consider(EntityUid uid)
        {
            if (TryComp<WGGivenFeatherComponent>(uid, out var given) && !found.Any(other => SamePerson(other.Comp.Name, other.Comp.Dna, given.Name, given.Dna)))
                found.Add((uid, given));
        }
    }

    private void OnStartup(Entity<WGPackBraidComponent> ent, ref ComponentStartup args)
    {
        ShowColors(ent);
    }

    private void OnBraidUsed(Entity<WGPackBraidComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (HasComp<FeatherComponent>(args.Used))
        {
            args.Handled = true;
            if (!TryComp<WGGivenFeatherComponent>(args.Used, out var given))
                _popup.PopupEntity(Loc.GetString("wg-pack-braid-not-given"), ent, args.User);
            else if (HasRoom(ent, given.Name, given.Dna, args.User))
                StartWork(ent, args.User, args.Used, new WGAddFeatherDoAfterEvent());
        }
        else if (HasComp<SharpComponent>(args.Used))
        {
            args.Handled = true;
            StartWork(ent, args.User, args.Used, new WGCutBraidDoAfterEvent());
        }
    }

    private void StartWork(Entity<WGPackBraidComponent> ent, EntityUid user, EntityUid used, DoAfterEvent ev)
    {
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.WorkTime, ev, ent, target: ent, used: used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnFeatherAdded(Entity<WGPackBraidComponent> ent, ref WGAddFeatherDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !TryComp<WGGivenFeatherComponent>(args.Used, out var given)
            || !HasRoom(ent, given.Name, given.Dna, args.User))
            return;

        args.Handled = true;
        WeaveIn(ent, (args.Used.Value, given));
    }

    /// <summary>The feathers come out whole, and anyone's to weave again. A friend's strand is lost.</summary>
    private void OnCut(Entity<WGPackBraidComponent> ent, ref WGCutBraidDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        foreach (var strand in ent.Comp.Strands)
        {
            if (!strand.Feather)
                continue;

            var feather = SpawnAtPosition(Feather, Transform(args.User).Coordinates);
            EnsureComp<FeatherComponent>(feather).Color = strand.Color;
            _appearance.SetData(feather, FeatherVisuals.FeatherColor, strand.Color);
            var given = EnsureComp<WGGivenFeatherComponent>(feather);
            given.Name = strand.Name;
            given.Dna = strand.Dna;
            if (strand.Dna.Length == 0)
                continue;

            var forensics = EnsureComp<ForensicsComponent>(feather);
            forensics.DNAs.Add(strand.Dna);
            forensics.CanDnaBeCleaned = false;
        }

        _popup.PopupEntity(Loc.GetString("wg-pack-braid-cut"), args.User, args.User);
        QueueDel(ent);
    }

    /// <summary>Holding the braid out to someone offers them a place in it.</summary>
    private void OnAfterInteract(Entity<WGPackBraidComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } friend || friend == args.User
            || !HasComp<HumanoidAppearanceComponent>(friend) || !HasComp<ActorComponent>(friend))
            return;

        args.Handled = true;
        TryOfferPlace(ent, args.User, friend);
    }

    /// <summary>Offers someone without feathers a place in the braid. They have to accept.</summary>
    public bool TryOfferPlace(Entity<WGPackBraidComponent> ent, EntityUid user, EntityUid friend)
    {
        if (HasComp<PreenableComponent>(friend))
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-own-feathers", ("friend", Identity.Entity(friend, EntityManager))), friend, user);
            return false;
        }

        if (!HasRoom(ent, Identity.Name(friend, EntityManager), DnaOf(friend), user))
            return false;

        if (!_ask.TryAsk(ent, friend, ent.Comp.PlaceAlert, ent.Comp.AskTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-asked", ("friend", Identity.Entity(friend, EntityManager))), friend, user);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-pack-braid-offer-self", ("friend", Identity.Entity(friend, EntityManager))), friend, user);
        _popup.PopupEntity(Loc.GetString("wg-pack-braid-offer-friend", ("user", Identity.Entity(user, EntityManager))), user, friend, PopupType.Medium);
        return true;
    }

    private void OnPlaceAccepted(Entity<WGPackBraidComponent> ent, ref WGAskAcceptedEvent args)
    {
        var friend = args.Asked;
        if (args.Alert != ent.Comp.PlaceAlert)
            return;

        if (!_interaction.InRangeUnobstructed(friend, ent.Owner, ent.Comp.Range))
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-gone"), friend, friend);
            return;
        }

        var name = Identity.Name(friend, EntityManager);
        if (!HasRoom(ent, name, DnaOf(friend), friend))
            return;

        var look = CompOrNull<HumanoidAppearanceComponent>(friend);
        ent.Comp.Strands.Add(new WGBraidStrand
        {
            Name = name,
            Dna = DnaOf(friend),
            Color = look?.CachedHairColor ?? look?.SkinColor ?? Color.White,
            Feather = false,
        });
        _forensics.TransferDna(ent, friend, false);
        Refresh(ent);
        _popup.PopupEntity(Loc.GetString("wg-pack-braid-placed", ("friend", Identity.Entity(friend, EntityManager))), friend);
    }

    /// <summary>Whether someone can still be woven in: the braid isn't full, and they aren't in it yet.</summary>
    private bool HasRoom(Entity<WGPackBraidComponent> ent, string name, string dna, EntityUid user)
    {
        if (ent.Comp.Strands.Count >= ent.Comp.MaxStrands)
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-full"), ent, user);
            return false;
        }

        if (!ent.Comp.Strands.Any(strand => SamePerson(strand.Name, strand.Dna, name, dna)))
            return true;

        _popup.PopupEntity(Loc.GetString("wg-pack-braid-already-in"), ent, user);
        return false;
    }

    private void WeaveIn(Entity<WGPackBraidComponent> braid, Entity<WGGivenFeatherComponent> feather)
    {
        braid.Comp.Strands.Add(new WGBraidStrand
        {
            Name = feather.Comp.Name,
            Dna = feather.Comp.Dna,
            Color = CompOrNull<FeatherComponent>(feather)?.Color ?? Color.White,
        });

        if (TryComp<ForensicsComponent>(feather, out var evidence))
        {
            _forensics.CopyForensicsFrom(evidence, braid);
            EnsureComp<ForensicsComponent>(braid).CanDnaBeCleaned = false;
        }

        Refresh(braid);
        QueueDel(feather);
    }

    private void Refresh(Entity<WGPackBraidComponent> ent)
    {
        ShowColors(ent);
        if (WGPackNames.PackOf(ent.Comp.Strands.Select(strand => strand.Name)) is { } pack)
            _meta.SetEntityName(ent, Loc.GetString("wg-pack-braid-name", ("pack", pack)));
    }

    /// <summary>Appearance data isn't saved, so a braid from storage gets its colors here too.</summary>
    private void ShowColors(Entity<WGPackBraidComponent> ent)
    {
        for (var i = 0; i < ent.Comp.Strands.Count && i <= (int) WGPackBraidLayers.Fourth; i++)
        {
            _appearance.SetData(ent, (WGPackBraidLayers) i, ent.Comp.Strands[i].Color);
        }
    }

    private void OnExamined(Entity<WGPackBraidComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (WGPackNames.PackOf(ent.Comp.Strands.Select(strand => strand.Name)) is { } pack)
            args.PushMarkup(Loc.GetString("wg-pack-braid-examine-pack", ("pack", FormattedMessage.EscapeText(pack))));

        PushNames(args, ent.Comp.Strands.Where(strand => strand.Feather), "wg-pack-braid-examine-feathers");
        PushNames(args, ent.Comp.Strands.Where(strand => !strand.Feather), "wg-pack-braid-examine-friends");
    }

    private void PushNames(ExaminedEvent args, IEnumerable<WGBraidStrand> strands, string key)
    {
        var names = strands.Select(strand => FormattedMessage.EscapeText(strand.Name)).ToList();
        if (names.Count > 0)
            args.PushMarkup(Loc.GetString(key, ("names", ContentLocalizationManager.FormatList(names))));
    }

    private bool IsTie(EntityUid uid) => TryComp<StackComponent>(uid, out var stack) && Ties.Contains(stack.StackTypeId);

    private string DnaOf(EntityUid uid) => CompOrNull<DnaComponent>(uid)?.DNA ?? string.Empty;

    /// <summary>By DNA where both have it, else by name.</summary>
    private static bool SamePerson(string name, string dna, string otherName, string otherDna)
    {
        return dna.Length > 0 && otherDna.Length > 0 ? dna == otherDna : name == otherName;
    }
}
