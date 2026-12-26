using System.Linq;
using Content.Client._WG.VerbMenu;
using Content.Client.Administration.Managers;
using Content.Client.Administration.Systems;
using Content.Client.ContextMenu.UI;
using Content.Shared._WG.VerbMenu;
using Content.Shared.Administration;
using Content.Shared.IdentityManagement;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.Verbs.UI;

// Fills the right-click menu: header, quick row, headings with their rows, and the staff block.
public sealed partial class VerbMenuUIController
{
    /// <summary>The menu's width. It is set, so a long row that arrives late doesn't move the menu.</summary>
    private const float WgWidth = 288;
    private const float WgCompactWidth = 240;

    /// <summary>What a row needs besides its text: picture, arrow and margins.</summary>
    private const float WgRowChrome = 2 * ContextMenuElement.ElementHeight + 4 * ContextMenuElement.ElementMargin + 8;

    [Dependency] private IClientAdminManager _wgAdmin = default!;
    [Dependency] private IConfigurationManager _wgConfig = default!;
    [Dependency] private IGameTiming _wgTiming = default!;
    [Dependency] private IPrototypeManager _wgPrototypes = default!;

    [UISystemDependency] private readonly WGVerbMenuSystem _wgVerbs = default!;

    private WGVerbMenuTop? _wgTop;
    private WGVerbTargetPrototype _wgTarget = default!;
    private bool _wgCompact;

    /// <summary>What the open menu is remembered by, for the room its late rows need.</summary>
    private string _wgRoomKey = string.Empty;

    /// <summary>The headings on show, top to bottom.</summary>
    private readonly List<WgSection> _wgSections = new();

    /// <summary>The rows that open a category, by the category's text. Smites and tricks share one.</summary>
    private readonly Dictionary<string, VerbMenuElement> _wgCategories = new();

    /// <summary>The short staff actions, by entry.</summary>
    private readonly Dictionary<string, VerbMenuElement> _wgStaffRows = new();

    /// <summary>Verbs that already stand in the quick row or among the short staff actions.</summary>
    private readonly HashSet<Verb> _wgAbove = new();

    /// <summary>A heading with its rows.</summary>
    private sealed class WgSection
    {
        public WGVerbGroupPrototype? Group;
        public WGVerbMenuHeading Heading = default!;

        /// <summary>The last control under this heading.</summary>
        public Control Last = default!;

        /// <summary>Room for late rows that is still free.</summary>
        public readonly List<Control> Room = new();
    }

    /// <summary>A row to be: a verb, or a category that opens a submenu.</summary>
    private readonly record struct WgItem(Verb? Verb, VerbCategory? Category, int Order);

    private float WgMenuWidth => _wgCompact ? WgCompactWidth : WgWidth;

    /// <summary>Whether the player gets the staff block for this target.</summary>
    private bool WgIsStaff()
    {
        return _wgAdmin.IsActive() && ExtraCategories.Any(category => _wgVerbs.GroupOf(category).Staff);
    }

    /// <summary>Readies a menu before it is filled.</summary>
    private void WgBegin(ContextMenuPopup menu, EntityUid user, bool force)
    {
        EntityUid? uid = EntityManager.TryGetEntity(CurrentTarget, out var found) ? found : null;
        _wgCompact = _wgConfig.GetCVar(WGVerbMenuCVars.Compact);
        _wgTarget = _wgVerbs.TargetOf(uid);

        _wgRoomKey = string.Empty;
        if (uid is { } entity)
        {
            var target = EntityManager.GetComponent<MetaDataComponent>(entity).EntityPrototype?.ID;
            var viewer = EntityManager.GetComponent<MetaDataComponent>(user).EntityPrototype?.ID;
            _wgRoomKey = $"{target}|{viewer}|{force}";
        }

        if (_wgTop == null || _wgTop.Disposed)
        {
            _wgTop = new WGVerbMenuTop();
            _wgTop.OnQuickKey += WgOnQuickKey;
            _wgTop.OnMove += WgMoveQuick;
            _wgTop.OnReset += WgResetQuick;
            _wgTop.OnDone += () => WgEdit(null);
            _wgTop.Search.OnTextChanged += args => WgSearch(args.Text);
            foreach (var control in _wgTop.PointerControls())
            {
                _context.WgKeepOpenFrom(control);
            }
        }

        _wgTop.Orphan();
        menu.Top.AddChild(_wgTop);
        menu.SetFixedWidth(WgMenuWidth);
        _wgTop.SetCompact(_wgCompact);
        _wgTop.SetTarget(uid, WgTargetName(uid, user), WgTargetDetail(uid, user), WgTargetStaffLine());
        WgStartKeys();
    }

    /// <summary>Forgets a menu that was closed.</summary>
    private void WgEnd(ContextMenuPopup menu)
    {
        WgStopKeys();
        WgForgetSearches();
        _wgSelected = null;
        _wgEditing = null;
        _wgSections.Clear();
        _wgCategories.Clear();
        _wgStaffRows.Clear();
        _wgAbove.Clear();

        if (_wgTop is { Disposed: false } top)
        {
            top.Orphan();
            top.Search.Text = string.Empty;
            top.ForgetVerbs();
            top.SetEditing(null);
            top.SetTarget(null, string.Empty, string.Empty);
        }

        if (menu.Disposed)
            return;

        if (menu.ShowsResults)
        {
            _context.WgClear(menu.Results);
            menu.ShowsResults = false;
        }

        menu.SetFixedWidth(null);
    }

    private string WgTargetName(EntityUid? uid, EntityUid user)
    {
        return uid is { } entity
            ? Identity.Name(entity, EntityManager, user)
            : Loc.GetString("wg-verb-menu-out-of-view");
    }

    /// <summary>The kind of target and how far it is.</summary>
    private string WgTargetDetail(EntityUid? uid, EntityUid user)
    {
        var detail = Loc.GetString(_wgTarget.Name);
        if (uid is { } entity && entity != user)
        {
            var transform = EntityManager.System<SharedTransformSystem>();
            var from = transform.GetMapCoordinates(user);
            var to = transform.GetMapCoordinates(entity);
            var away = from.MapId == to.MapId && from.MapId != MapId.Nullspace ? (int) MathF.Round((to.Position - from.Position).Length()) : 0;
            if (away > 0)
                detail = Loc.GetString("wg-verb-menu-detail-away", ("kind", detail), ("distance", away));
        }

        return detail;
    }

    /// <summary>The target's number and player for staff, or null. The number comes first, as only the end is cut.</summary>
    private string? WgTargetStaffLine()
    {
        if (!_wgAdmin.HasFlag(AdminFlags.Admin))
            return null;

        var player = EntityManager.System<AdminSystem>().PlayerList.FirstOrDefault(info => info.NetEntity == CurrentTarget)?.Username;
        return player == null
            ? Loc.GetString("wg-verb-menu-detail-staff", ("id", CurrentTarget.ToString()))
            : Loc.GetString("wg-verb-menu-detail-player", ("id", CurrentTarget.ToString()), ("player", player));
    }

    /// <summary>Fills an empty menu with <see cref="CurrentVerbs"/>.</summary>
    /// <param name="keepRoom">Whether to leave room for the verbs the server sent the last time.</param>
    private void FillVerbPopup(ContextMenuPopup popup, bool keepRoom = true)
    {
        _wgSections.Clear();
        _wgCategories.Clear();
        _wgStaffRows.Clear();
        _wgAbove.Clear();
        WgBindQuick();

        var staff = WgIsStaff();
        var staffVerbs = staff ? WgFindStaffVerbs() : null;
        if (_wgCompact)
            WgAddCompactQuick(popup);

        var items = WgCollect(CurrentVerbs, ExtraCategories);
        var rooms = keepRoom ? _wgRooms.GetValueOrDefault(_wgRoomKey) : null;
        foreach (var group in _wgVerbs.Groups)
        {
            var room = rooms?.GetValueOrDefault(group.ID) ?? 0;
            var isStaffBlock = group.Staff && staffVerbs != null;
            items.TryGetValue(group.ID, out var rows);
            if (rows == null && room == 0 && !isStaffBlock)
                continue;

            var section = WgAddSection(popup, group, Loc.GetString(group.Name), group.Icon);
            if (isStaffBlock)
            {
                foreach (var (entry, verb) in staffVerbs!)
                {
                    WgAppend(popup, section, WgMakeStaffRow(entry, verb));
                }
            }

            foreach (var item in WgSort(rows))
            {
                WgAppend(popup, section, WgMakeRow(item));
            }

            section.Heading.Shown = rows != null || isStaffBlock;
            for (var i = 0; i < room; i++)
            {
                var free = new WGVerbMenuRoom { SetHeight = ContextMenuElement.ElementHeight + 2 * ContextMenuElement.ElementMargin };
                WgAppend(popup, section, free);
                section.Room.Add(free);
            }
        }

        popup.InvalidateMeasure();
    }

    /// <summary>Sorts verbs to their headings. A category counts once, whatever is in it.</summary>
    private Dictionary<string, List<WgItem>> WgCollect(IEnumerable<Verb> verbs, IEnumerable<VerbCategory> categories)
    {
        var items = new Dictionary<string, List<WgItem>>();
        var listed = new HashSet<string>();
        foreach (var verb in verbs)
        {
            if (_wgAbove.Contains(verb))
                continue;

            if (verb.Category != null)
            {
                AddCategory(RootCategory(verb.Category));
                continue;
            }

            var entry = _wgVerbs.EntryOf(verb);
            Add(_wgVerbs.GroupOf(verb, entry), new WgItem(verb, null, entry?.Order ?? 0));
        }

        foreach (var category in categories)
        {
            AddCategory(category);
        }

        return items;

        void AddCategory(VerbCategory category)
        {
            if (!listed.Add(WgIsTricks(category) ? VerbCategory.Smite.Text : category.Text))
                return;

            // Submenus go below the plain actions, in the order the heading lists them.
            var group = _wgVerbs.GroupOf(category);
            var order = group.Categories.FindIndex(id => Loc.GetString(id) == category.Text);
            Add(group, new WgItem(null, category, 1000 + (order < 0 ? group.Categories.Count : order)));
        }

        void Add(WGVerbGroupPrototype group, WgItem item)
        {
            if (!items.TryGetValue(group.ID, out var list))
                items[group.ID] = list = new List<WgItem>();
            list.Add(item);
        }
    }

    /// <summary>Rows by their order; those with the same one stay in the order of the verbs.</summary>
    private static IEnumerable<WgItem> WgSort(List<WgItem>? items)
    {
        return items?.OrderBy(item => item.Order) ?? Enumerable.Empty<WgItem>();
    }

    /// <summary>Adds a heading at the end of the menu.</summary>
    private WgSection WgAddSection(ContextMenuPopup popup, WGVerbGroupPrototype? group, string name, string icon)
    {
        var heading = new WGVerbMenuHeading(name, icon);
        popup.MenuBody.AddChild(heading);
        var section = new WgSection { Group = group, Heading = heading, Last = heading };
        _wgSections.Add(section);
        return section;
    }

    /// <summary>Adds a control at the end of a section.</summary>
    private void WgAppend(ContextMenuPopup popup, WgSection section, Control control)
    {
        var index = section.Last.GetPositionInParent() + 1;
        section.Last = control;
        if (control is ContextMenuElement element)
        {
            _context.WgAddElement(popup, popup.MenuBody, element, index);
            return;
        }

        popup.MenuBody.AddChild(control);
        control.SetPositionInParent(index);
    }

    private VerbMenuElement WgMakeRow(WgItem item)
    {
        return item.Verb != null ? WgMakeVerbRow(item.Verb) : WgMakeCategoryRow(item.Category!);
    }

    /// <summary>A row for a verb, with the icon and name the menu has for it.</summary>
    private VerbMenuElement WgMakeVerbRow(Verb verb)
    {
        var element = new VerbMenuElement(verb);
        var entry = _wgVerbs.EntryOf(verb);
        var name = _wgVerbs.NameOf(verb, entry);
        if (name != WGVerbMenuSystem.Plain(verb.Text))
            element.WgSetName(name);
        if (entry?.Icon is { } icon)
            element.WgSetIcon(icon);
        if (!verb.ConfirmationPopup && _wgVerbs.Asks(verb))
            element.WgShowAsks();

        element.WgSetTextWidth(WgMenuWidth - WgRowChrome);
        return element;
    }

    /// <summary>A row that opens a category. What is in it is made when it is opened.</summary>
    private VerbMenuElement WgMakeCategoryRow(VerbCategory category)
    {
        if (WgIsTricks(category))
            return WgMakeTricksRow();

        var style = CurrentVerbs.FirstOrDefault(verb => verb.Category?.Text == category.Text)?.TextStyleClass ?? Verb.DefaultTextStyleClass;
        var element = new VerbMenuElement(category, style);
        if (category.Icon == null)
            element.WgSetIcon(_wgVerbs.GroupOf(category).Icon);

        element.WgSetTextWidth(WgMenuWidth - WgRowChrome);
        element.SubMenuFactory = () => WgFillCategory(category, element);
        _wgCategories[category.Text] = element;
        return element;
    }

    private void WgFillCategory(VerbCategory category, VerbMenuElement element)
    {
        var menu = new ContextMenuPopup(_context, element);
        var drawIcons = WgDrawsIcons(category);
        foreach (var verb in CurrentVerbs)
        {
            if (verb.Category?.Text == category.Text)
                _context.AddElement(menu, WgMakeCategoryVerb(category, verb, drawIcons));
        }

        AddChildCategories(category, menu);
        menu.MenuBody.Columns = category.Columns;

        // The width late verbs will need is there from the start: a menu that widens near the edge of the screen moves.
        if (category.IconsOnly)
            menu.MenuBody.MinWidth = category.Columns * (ContextMenuElement.ElementHeight + 2 * ContextMenuElement.ElementMargin);
        else
            menu.SetFixedWidth(WgMenuWidth);
    }

    /// <summary>Adds a row that opens a category to a menu.</summary>
    public void AddVerbCategory(VerbCategory category, ContextMenuPopup popup)
    {
        if (ExtraCategories.Contains(category) || HasVerbsUnder(category))
            _context.AddElement(popup, WgMakeCategoryRow(category));
    }

    private VerbMenuElement WgMakeCategoryVerb(VerbCategory category, Verb verb, bool drawIcons)
    {
        if (category.IconsOnly)
            return new VerbMenuElement(verb) { IconVisible = drawIcons, TextVisible = false };

        var element = WgMakeVerbRow(verb);
        element.IconVisible = drawIcons || _wgVerbs.EntryOf(verb)?.Icon != null;
        return element;
    }

    private bool WgDrawsIcons(VerbCategory category)
    {
        return CurrentVerbs.Any(verb => verb.Category?.Text == category.Text
            && (verb.Icon != null || verb.IconEntity != null || _wgVerbs.EntryOf(verb)?.Icon != null));
    }

    private static bool WgIsTricks(VerbCategory category)
    {
        return category.Text == VerbCategory.Smite.Text || category.Text == VerbCategory.Tricks.Text;
    }

    private static bool WgIsTrick(Verb verb)
    {
        return verb.Category is { } category && WgIsTricks(category);
    }

    /// <summary>The row that opens smites and tricks, as one list by name with a search.</summary>
    private VerbMenuElement WgMakeTricksRow()
    {
        var element = new VerbMenuElement(Loc.GetString("wg-verb-menu-tricks"), "skull");
        element.WgSetTextWidth(WgMenuWidth - WgRowChrome);
        element.SubMenuFactory = () => WgFillTricks(element);
        _wgCategories[VerbCategory.Smite.Text] = element;
        _wgCategories[VerbCategory.Tricks.Text] = element;
        return element;
    }

    private void WgFillTricks(VerbMenuElement element)
    {
        var menu = new ContextMenuPopup(_context, element);
        menu.SetFixedWidth(WgWidth);
        WgAddSubSearch(menu, WgIsTrick);
        WgAddTricks(menu, CurrentVerbs.Where(WgIsTrick));
    }

    /// <summary>Adds smites and tricks to their list, sorted by the name shown.</summary>
    private void WgAddTricks(ContextMenuPopup menu, IEnumerable<Verb> verbs)
    {
        foreach (var verb in verbs.OrderBy(verb => _wgVerbs.NameOf(verb, _wgVerbs.EntryOf(verb)), StringComparer.CurrentCultureIgnoreCase))
        {
            _context.AddElement(menu, WgMakeVerbRow(verb));
        }
    }

    /// <summary>The short staff actions for this kind of target with the verbs on offer for them.</summary>
    private List<(WGVerbEntryPrototype Entry, Verb? Verb)> WgFindStaffVerbs()
    {
        var actions = new List<(WGVerbEntryPrototype, Verb?)>();
        foreach (var id in _wgTarget.StaffActions)
        {
            if (!_wgPrototypes.TryIndex(id, out var entry))
                continue;

            var verb = CurrentVerbs.FirstOrDefault(verb => _wgVerbs.Matches(entry, verb));
            if (verb != null)
                _wgAbove.Add(verb);
            actions.Add((entry, verb));
        }

        return actions;
    }

    /// <summary>A short staff action, greyed until its verb is on offer.</summary>
    private VerbMenuElement WgMakeStaffRow(WGVerbEntryPrototype entry, Verb? verb)
    {
        VerbMenuElement element;
        if (verb != null)
        {
            element = WgMakeVerbRow(verb);
        }
        else
        {
            var (name, icon) = _wgVerbs.Describe($"e:{entry.ID}");
            element = new VerbMenuElement(name, icon);
            element.WgSetUnavailable();
            element.WgSetTextWidth(WgMenuWidth - WgRowChrome);
        }

        _wgStaffRows[entry.ID] = element;
        return element;
    }
}
