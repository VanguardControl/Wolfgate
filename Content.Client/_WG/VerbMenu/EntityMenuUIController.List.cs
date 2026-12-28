using System.Linq;
using Content.Client._WG.VerbMenu;
using Content.Client.Hands.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.Components;
using Content.Shared.Input;
using Content.Shared.Item;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Tools.Components;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Whitelist;
using Content.Shared.Wires;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using static Robust.Client.Input.Keyboard;

namespace Content.Client.ContextMenu.UI;

// The list of things a right-click opens: a search narrows it, and picking with Ctrl held keeps it open.
public sealed partial class EntityMenuUIController
{
    /// <summary>How wide the list is at least while it is searched, so the text has room.</summary>
    private const float WgSearchWidth = 160;

    /// <summary>What each listed entity was in or on when the list opened.</summary>
    private readonly Dictionary<EntityUid, EntityUid> _wgParents = new();

    [Dependency] private IPrototypeManager _wgPrototypes = default!;

    private LineEdit? _wgListSearch;
    private Label? _wgListNone;

    /// <summary>Starts listening for keys, once the list is open and if it has a search.</summary>
    private void WgListOpened()
    {
        if (_context.WgClassic || !_context.WgParts.Search)
            return;

        _context.OnContextClosed += WgListClosed;
        _inputManager.FirstChanceOnKeyEvent += WgOnListKey;
        if (_context.RootMenu.MenuBody.ChildCount > ContextMenuPopup.MaxItemsBeforeScroll)
            WgShowListSearch();
    }

    private void WgListClosed()
    {
        _context.OnContextClosed -= WgListClosed;
        _inputManager.FirstChanceOnKeyEvent -= WgOnListKey;
        if (_wgListSearch == null)
            return;

        // Taking the field out also gives the keyboard back to the game.
        _wgListSearch.Orphan();
        _wgListNone?.Orphan();
        _wgListSearch = null;
        _wgListNone = null;
        _context.RootMenu.SetFixedWidth(null);
    }

    private LineEdit WgShowListSearch()
    {
        if (_wgListSearch != null)
            return _wgListSearch;

        _wgListSearch = WGVerbMenuTop.MakeSearch();
        _wgListSearch.PlaceHolder = Loc.GetString("wg-verb-menu-list-search");
        _wgListSearch.OnTextChanged += _ => WgSearchList();
        _wgListNone = new Label
        {
            Text = Loc.GetString("wg-verb-menu-list-none"),
            Margin = new Thickness(8, 6),
            StyleClasses = { WGVerbMenuTop.StyleClassSmall },
            Visible = false,
        };
        _context.RootMenu.Top.AddChild(_wgListSearch);
        _context.RootMenu.Top.AddChild(_wgListNone);
        return _wgListSearch;
    }

    private void WgSearchList()
    {
        var root = _context.RootMenu;
        _context.WgCancelTimers();
        _context.CloseSubMenus(root);
        if (root.Width > 0)
            root.SetFixedWidth(MathF.Max(root.Width, WgSearchWidth));

        WgApplySearch();
    }

    /// <summary>Shows the rows that fit the search, also after something dropped out of the list.</summary>
    private void WgApplySearch()
    {
        if (_wgListSearch == null || _wgListNone == null)
            return;

        var root = _context.RootMenu;
        _wgListNone.Visible = !WgFilterRows(root, _wgListSearch.Text.Trim());

        // A submenu doesn't stay behind without its row.
        if (root.MenuBody.Children.Any(row => row is EntityMenuElement { Visible: false, MadeSubMenu.Visible: true }))
            _context.CloseSubMenus(root);
    }

    /// <summary>Hides the rows whose name doesn't have the text. A group stays while anything in it does.</summary>
    private static bool WgFilterRows(ContextMenuPopup menu, string wanted)
    {
        var any = false;
        foreach (var row in menu.MenuBody.Children.OfType<EntityMenuElement>())
        {
            row.Visible = row.Entity != null
                ? row.WgName.Contains(wanted, StringComparison.CurrentCultureIgnoreCase)
                : row.MadeSubMenu is { } group && WgFilterRows(group, wanted);
            any |= row.Visible;
        }

        return any;
    }

    private void WgOnListKey(KeyEventArgs args, KeyEventType type)
    {
        if (type == KeyEventType.Up || args.Handled || args.Alt || args.Control || args.System)
            return;

        if (WgPressListKey(args.Key, type == KeyEventType.Repeat || args.IsRepeat))
            args.Handle();
    }

    /// <summary>
    /// Handles a key while the list is open. False leaves it to the search field or the key's binding, so a player walks on
    /// until they press Tab or click the field.
    /// </summary>
    private bool WgPressListKey(Key key, bool repeat)
    {
        if (!_context.RootMenu.Visible)
            return false;

        // With the focus elsewhere somebody types in another field, such as the search of the menu beside the list.
        var focused = UIManager.KeyboardFocused;
        if (focused != null && focused != _wgListSearch)
            return false;

        var text = _wgListSearch?.Text ?? string.Empty;
        if (key == Key.Escape)
        {
            // Without a field the engine closes the menu.
            if (_wgListSearch == null || text.Length == 0 && focused == null)
                return false;

            if (text.Length > 0)
                _wgListSearch.SetText(string.Empty, true);
            else
                _context.Close();
            return true;
        }

        if (focused != null)
            return false;

        // Tab is the search of an entity's own menu while one is open beside the list. All other keys keep their bindings.
        if (key != Key.Tab || repeat || _verb.OpenMenu is { Visible: true })
            return false;

        WgShowListSearch().GrabKeyboardFocus();
        return true;
    }

    /// <summary>
    /// Whether a press picks something up and leaves the list open: any click with Ctrl held on an item. Ctrl with a click is
    /// also how things are pulled, which other things than items still are, and in the classic menu everything.
    /// </summary>
    private bool WgKeepsList(BoundKeyFunction function, EntityUid entity)
    {
        return !_context.WgClassic
            && (function == EngineKeyFunctions.Use || function == ContentKeyFunctions.TryPullObject)
            && _inputManager.IsKeyDown(Key.Control)
            && _entityManager.HasComponent<ItemComponent>(entity);
    }

    /// <summary>
    /// Lets go of the click again. The game takes no second press of a function that is still down, and what the player lets
    /// go of is Ctrl with a click, not this one.
    /// </summary>
    private static void WgRelease(InputSystem input, ICommonSession session, BoundKeyFunction function, ClientFullInputCmdMessage press)
    {
        input.HandleInputCommand(session, function, new ClientFullInputCmdMessage(press.Tick, press.SubTick, press.InputFunctionId)
        {
            State = BoundKeyState.Up,
            Coordinates = press.Coordinates,
            ScreenCoordinates = press.ScreenCoordinates,
            Uid = press.Uid,
        });
    }

    /// <summary>
    /// Readies the hands to pick an item up. With something in the active hand that has no use for the item, it goes to a
    /// free hand as a click on that hand does. False when there is none, so a click could do nothing.
    /// </summary>
    private bool WgReadyHand(EntityUid item)
    {
        if (_playerManager.LocalEntity is not { } player
            || !_entityManager.TryGetComponent(player, out HandsComponent? hands)
            || hands.ActiveHandEntity is not { } held
            || held == item
            || WgHasUseFor(player, held, item))
            return true;

        var system = _systemManager.GetEntitySystem<HandsSystem>();
        if (!system.TryGetEmptyHand(player, out var free, hands))
            return false;

        system.UIHandClick(hands, free.Name);
        return true;
    }

    /// <summary>
    /// Whether a click with one item on another does something, as far as the client can tell: a bag takes it up, stacks
    /// merge, it goes into the other, liquid or ammunition moves over, a tool opens it, or it offers an action on it.
    /// </summary>
    private bool WgHasUseFor(EntityUid player, EntityUid held, EntityUid item)
    {
        var storage = _systemManager.GetEntitySystem<SharedStorageSystem>();
        if (_entityManager.TryGetComponent(held, out StorageComponent? bag) && bag.QuickInsert && storage.CanInsert(held, item, out _, bag))
            return true;
        if (_entityManager.TryGetComponent(item, out StorageComponent? into) && into.ClickInsert && storage.CanInsert(item, held, out _, into))
            return true;

        if (_entityManager.TryGetComponent(held, out StackComponent? stack)
            && _entityManager.TryGetComponent(item, out StackComponent? other)
            && stack.StackTypeId == other.StackTypeId
            && _systemManager.GetEntitySystem<SharedStackSystem>().GetAvailableSpace(stack) > 0)
            return true;

        if (_entityManager.TryGetComponent(item, out ItemSlotsComponent? slots))
        {
            var system = _systemManager.GetEntitySystem<ItemSlotsSystem>();
            foreach (var slot in slots.Slots.Values)
            {
                if (slot.InsertOnInteract && system.CanInsert(item, held, player, slot, slot.Swap))
                    return true;
            }
        }

        if (_entityManager.HasComponent<SolutionContainerManagerComponent>(item)
            && (_entityManager.HasComponent<SolutionTransferComponent>(held) || _entityManager.HasComponent<InjectorComponent>(held)))
            return true;

        if (WgLoads(held, item))
            return true;

        if (_entityManager.HasComponent<ToolComponent>(held) && _entityManager.HasComponent<WiresPanelComponent>(item))
            return true;

        return _verbSystem.GetLocalVerbs(item, player, typeof(UtilityVerb)).Any(verb => !verb.Disabled);
    }

    /// <summary>
    /// Whether a click with rounds, or with a box that gives its own, loads a magazine, box, gun or revolver: it has space
    /// and takes that kind, as <see cref="SharedGunSystem"/> asks.
    /// </summary>
    private bool WgLoads(EntityUid held, EntityUid item)
    {
        EntityWhitelist? takes;
        var takesAll = false;
        if (_entityManager.TryGetComponent(item, out BallisticAmmoProviderComponent? into))
        {
            if (into.Entities.Count + (into.InfiniteUnspawned ? 0 : into.UnspawnedCount) >= into.Capacity)
                return false;

            takes = into.Whitelist;
            takesAll = into.IgnoreWhitelist;
        }
        else if (_entityManager.TryGetComponent(item, out RevolverAmmoProviderComponent? revolver))
        {
            // An empty speed loader has nothing to put in.
            if (!WgHasFreeChamber(revolver)
                || _entityManager.HasComponent<SpeedLoaderComponent>(held)
                && _entityManager.TryGetComponent(held, out BallisticAmmoProviderComponent? loader)
                && loader.Entities.Count + loader.UnspawnedCount == 0)
                return false;

            takes = revolver.Whitelist;
        }
        else
            return false;

        var whitelists = _systemManager.GetEntitySystem<EntityWhitelistSystem>();
        if (takesAll || whitelists.IsWhitelistPass(takes, held))
            return true;

        if (takes == null || !_entityManager.TryGetComponent(held, out BallisticAmmoProviderComponent? box) || !box.MayTransfer)
            return false;

        // The box gives the round that was put in last, and then those that aren't made yet.
        if (box.Entities.Count > 0)
            return whitelists.IsWhitelistPass(takes, box.Entities[^1]);

        return box.UnspawnedCount > 0
            && !box.InfiniteUnspawned
            && box.Proto is { } id
            && _wgPrototypes.TryIndex(id, out var round)
            && WgAllows(takes, round);
    }

    /// <summary>Whether a revolver has a chamber with neither a round nor a spent case in it.</summary>
    private static bool WgHasFreeChamber(RevolverAmmoProviderComponent revolver)
    {
        for (var i = 0; i < revolver.AmmoSlots.Count && i < revolver.Chambers.Length; i++)
        {
            if (revolver.AmmoSlots[i] == null && revolver.Chambers[i] == null)
                return true;
        }

        return false;
    }

    /// <summary>Whether a whitelist lets in what a prototype makes, by the tags and components that ammunition goes by.</summary>
    private bool WgAllows(EntityWhitelist whitelist, EntityPrototype prototype)
    {
        if (whitelist.Components?.Any(name => prototype.Components.ContainsKey(name)) == true)
            return true;

        var tags = _systemManager.GetEntitySystem<TagSystem>();
        return whitelist.Tags != null
            && prototype.TryComp(out TagComponent? tag, _entityManager.ComponentFactory)
            && whitelist.Tags.Any(wanted => tags.HasTag(tag, wanted));
    }

    /// <summary>The first thing in a group that the search hasn't hidden.</summary>
    private EntityUid? WgFirstListed(EntityMenuElement group)
    {
        return group.MadeSubMenu?.MenuBody.Children.OfType<EntityMenuElement>()
            .FirstOrDefault(row => row.Visible && !_entityManager.Deleted(row.Entity))?.Entity;
    }

    /// <summary>
    /// Whether a listed thing was put away since: into a hand, a bag or a locker, whoever did it. The classic menu keeps it.
    /// </summary>
    private bool WgPutAway(EntityUid entity, TransformComponent xform)
    {
        return !_context.WgClassic
            && _wgParents.TryGetValue(entity, out var parent)
            && parent != xform.ParentUid
            && (_entityManager.GetComponent<MetaDataComponent>(entity).Flags & MetaDataFlags.InContainer) != 0;
    }
}
