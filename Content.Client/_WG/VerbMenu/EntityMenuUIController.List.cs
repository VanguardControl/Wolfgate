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
using Content.Shared.Tools.Components;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wires;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Player;
using static Robust.Client.Input.Keyboard;

namespace Content.Client.ContextMenu.UI;

// The list of things a right-click opens: typing narrows it, and picking with Ctrl held keeps it open.
public sealed partial class EntityMenuUIController
{
    /// <summary>How wide the list is at least while it is searched, so the text has room.</summary>
    private const float WgSearchWidth = 160;

    /// <summary>What each listed entity was in or on when the list opened.</summary>
    private readonly Dictionary<EntityUid, EntityUid> _wgParents = new();

    private LineEdit? _wgListSearch;
    private Label? _wgListNone;

    /// <summary>Starts listening for typing, once the list is open.</summary>
    private void WgListOpened()
    {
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
        _wgListSearch.OnTextChanged += args => WgSearchList(args.Text.Trim());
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

    private void WgSearchList(string wanted)
    {
        var root = _context.RootMenu;
        _context.WgCancelTimers();
        _context.CloseSubMenus(root);
        if (root.Width > 0)
            root.SetFixedWidth(MathF.Max(root.Width, WgSearchWidth));

        var found = WgFilterRows(root, wanted);
        if (_wgListNone != null)
            _wgListNone.Visible = !found;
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

    /// <summary>Handles a key while the list is open. False leaves it to the search field or the key's binding.</summary>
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

        // A click on a row takes the focus from the field, but not the text.
        if (key == Key.BackSpace && text.Length > 0)
        {
            WgType(text.Substring(0, text.Length - 1));
            return true;
        }

        // A key held since before the list opened goes on walking.
        if (repeat || WgLetterOf(key) is not { } letter)
            return false;

        WgType(text + letter);
        return true;
    }

    /// <summary>Puts a text into the search and gives it the keyboard, so the rest of the typing goes there by itself.</summary>
    private void WgType(string text)
    {
        var field = WgShowListSearch();
        field.GrabKeyboardFocus();
        field.IgnoreNext = true; // the letter may come again as text input
        field.SetText(text, true);
    }

    /// <summary>The letter or digit on a key in the player's keyboard layout, or null.</summary>
    private string? WgLetterOf(Key key)
    {
        var name = _inputManager.GetKeyName(key);
        if (name.Length == 1)
            return char.IsLetterOrDigit(name[0]) ? name.ToLowerInvariant() : null;

        // Without a window keys have no names.
        return name.Length == 0 && key is >= Key.A and <= Key.Z ? ((char) ('a' + (key - Key.A))).ToString() : null;
    }

    /// <summary>
    /// Whether a press picks something up and leaves the list open: any click with Ctrl held on an item. Ctrl with a click is
    /// also how things are pulled, which other things than items still are.
    /// </summary>
    private bool WgKeepsList(BoundKeyFunction function, EntityUid entity)
    {
        return (function == EngineKeyFunctions.Use || function == ContentKeyFunctions.TryPullObject)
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

        foreach (var name in hands.SortedHands)
        {
            if (!hands.Hands.TryGetValue(name, out var hand) || !hand.IsEmpty)
                continue;

            _systemManager.GetEntitySystem<HandsSystem>().UIHandClick(hands, name);
            return true;
        }

        return false;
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

        if (WgFillsAmmo(held, item) || WgFillsAmmo(item, held))
            return true;

        if (_entityManager.HasComponent<ToolComponent>(held) && _entityManager.HasComponent<WiresPanelComponent>(item))
            return true;

        return _verbSystem.GetLocalVerbs(item, player, typeof(UtilityVerb)).Any(verb => !verb.Disabled);
    }

    /// <summary>Whether the first holds loose rounds and the second is rounds, or holds them too.</summary>
    private bool WgFillsAmmo(EntityUid box, EntityUid rounds)
    {
        return _entityManager.HasComponent<BallisticAmmoProviderComponent>(box)
            && (_entityManager.HasComponent<CartridgeAmmoComponent>(rounds) || _entityManager.HasComponent<BallisticAmmoProviderComponent>(rounds));
    }

    /// <summary>The first thing in a group that the search hasn't hidden.</summary>
    private EntityUid? WgFirstListed(EntityMenuElement group)
    {
        return group.MadeSubMenu?.MenuBody.Children.OfType<EntityMenuElement>()
            .FirstOrDefault(row => row.Visible && !_entityManager.Deleted(row.Entity))?.Entity;
    }

    /// <summary>Whether a listed thing was put away since: into a hand, a bag or a locker, whoever did it.</summary>
    private bool WgPutAway(EntityUid entity, TransformComponent xform)
    {
        return _wgParents.TryGetValue(entity, out var parent)
            && parent != xform.ParentUid
            && (_entityManager.GetComponent<MetaDataComponent>(entity).Flags & MetaDataFlags.InContainer) != 0;
    }
}
