using System.Linq;
using Content.Shared._WG.Proteans;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Strip;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Searching a cuffed Protean: its harness can't be stripped off, so someone else can open its storage on its back,
/// for as long as it stays cuffed and within reach.
/// </summary>
public sealed partial class WGProteanHarnessSystem
{
    [Dependency] private SharedCuffableSystem _cuffs = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedStrippableSystem _strippable = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private void InitializeSearch()
    {
        SubscribeLocalEvent<WGProteanPatternsComponent, GetVerbsEvent<Verb>>(OnSearchVerb);
        SubscribeLocalEvent<WGProteanPatternsComponent, WGProteanSearchDoAfterEvent>(OnSearched);
        SubscribeLocalEvent<WGProteanPatternsComponent, CuffedStateChangeEvent>(OnCuffsChanged);
        SubscribeLocalEvent<WGProteanHarnessComponent, BoundUIClosedEvent>(OnStorageClosed);
    }

    /// <summary>The harness of a Protean someone may search: cuffed, and wearing it itself.</summary>
    private EntityUid? Searchable(EntityUid protean)
    {
        return TryComp(protean, out CuffableComponent? cuffable)
               && _cuffs.IsCuffed((protean, cuffable))
               && _inventory.TryGetSlotEntity(protean, BackSlot, out var back)
               && TryComp(back, out WGProteanHarnessComponent? harness)
               && harness.Protean == protean
            ? back
            : null;
    }

    private void OnSearchVerb(Entity<WGProteanPatternsComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Hands == null || args.User == ent.Owner || Searchable(ent) == null)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-protean-harness-search-verb"),
            Act = () => StartSearch(ent, user),
        });
    }

    /// <summary>Starts going through a cuffed Protean's harness, with the warning and time of stripping its back slot.</summary>
    public bool StartSearch(Entity<WGProteanPatternsComponent> ent, EntityUid user)
    {
        if (user == ent.Owner || Searchable(ent) is not { } harness)
            return false;

        var (time, stealth) = _strippable.GetStripTimeModifiers(user, ent, harness, ent.Comp.SearchTime);
        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, time, new WGProteanSearchDoAfterEvent(), ent, target: ent)
        {
            Hidden = stealth,
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true,
            DuplicateCondition = DuplicateConditions.SameTarget | DuplicateConditions.SameEvent,
        });
        if (!started)
            return false;

        if (!stealth)
            _popup.PopupEntity(Loc.GetString("wg-protean-harness-search-alert", ("user", Identity.Entity(user, EntityManager))), ent, ent, PopupType.Large);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low,
            $"{ToPrettyString(user):actor} is trying to {(stealth ? "stealthily " : "")}search {ToPrettyString(ent.Owner):target}'s harness {ToPrettyString(harness):harness}");
        return true;
    }

    private void OnSearched(Entity<WGProteanPatternsComponent> ent, ref WGProteanSearchDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || Searchable(ent) is not { } harness)
            return;

        args.Handled = true;

        // Opening a window may close this one's predecessor, which takes the marker off again.
        _ui.CloseUi(harness, StorageComponent.StorageUiKey.Key, args.User);
        var searcher = EnsureComp<WGProteanSearcherComponent>(args.User);
        searcher.Harness = harness;
        Dirty(args.User, searcher);
        _storage.OpenStorageUI(harness, args.User, silent: false);
        if (!_ui.IsUiOpen(harness, StorageComponent.StorageUiKey.Key, args.User))
        {
            RemComp(args.User, searcher);
            return;
        }

        _adminLog.Add(LogType.WGProtean, LogImpact.Medium,
            $"{ToPrettyString(args.User):actor} opened {ToPrettyString(ent.Owner):target}'s harness {ToPrettyString(harness):harness} to search it");
    }

    /// <summary>Freed hands end the search.</summary>
    private void OnCuffsChanged(Entity<WGProteanPatternsComponent> ent, ref CuffedStateChangeEvent args)
    {
        if (GetHarness(ent) is not { } harness || Searchable(ent) != null)
            return;

        foreach (var actor in _ui.GetActors(harness.Owner, StorageComponent.StorageUiKey.Key).ToArray())
        {
            if (CompOrNull<WGProteanSearcherComponent>(actor)?.Harness == harness.Owner)
                _ui.CloseUi(harness.Owner, StorageComponent.StorageUiKey.Key, actor);
        }
    }

    private void OnStorageClosed(Entity<WGProteanHarnessComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.UiKey is StorageComponent.StorageUiKey
            && CompOrNull<WGProteanSearcherComponent>(args.Actor)?.Harness == ent.Owner)
            RemComp<WGProteanSearcherComponent>(args.Actor);
    }
}
