using System.Linq;
using Content.Client._WG.VerbMenu;
using Content.Client.ContextMenu.UI;
using Content.Shared._WG.VerbMenu;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client.Verbs.UI;

// Puts the server's verbs into the open menu, each at the place it always has.
public sealed partial class VerbMenuUIController
{
    /// <summary>How long a late row ignores presses, for a press that was meant for what was there before.</summary>
    private static readonly TimeSpan WgLateDelay = TimeSpan.FromSeconds(0.25);

    /// <summary>How long room is kept for the server's answer. Without one, blank rows would stay.</summary>
    private static readonly TimeSpan WgRoomWait = TimeSpan.FromSeconds(1);

    private const int WgMaxRoom = 10;
    private const int WgMaxRoomKeys = 200;

    /// <summary>How many late rows each heading got the last time, by kind of entity and viewer.</summary>
    private readonly Dictionary<string, Dictionary<string, int>> _wgRooms = new();

    /// <summary>How many late rows each heading got in the open menu, over all the server's answers.</summary>
    private readonly Dictionary<string, int> _wgLateRows = new();

    /// <summary>When the room in the open menu is given up, in real time. Null while there is none.</summary>
    private TimeSpan? _wgRoomUntil;

    public override void FrameUpdate(FrameEventArgs args)
    {
        if (_wgRoomUntil is not { } until || _wgTiming.RealTime < until)
            return;

        _wgRoomUntil = null;
        if (OpenMenu is not { Visible: true, Disposed: false } menu)
            return;

        _context.WgNewRowsReadyAt = _wgTiming.RealTime + WgLateDelay;
        try
        {
            WgSettle(menu);
        }
        finally
        {
            _context.WgNewRowsReadyAt = TimeSpan.Zero;
        }
    }

    /// <summary>
    /// Adds verbs from the server to <see cref="CurrentVerbs"/> and to the open menu.
    /// </summary>
    private void WgAddAnswer(List<Verb>? verbs, ContextMenuPopup popup)
    {
        // Set for whatever gets added below, by whichever way, so no late row takes a press meant for something else.
        _context.WgNewRowsReadyAt = _wgTiming.RealTime + WgLateDelay;
        try
        {
            WgAddServerVerbs(verbs, popup);
        }
        finally
        {
            _context.WgNewRowsReadyAt = TimeSpan.Zero;
        }
    }

    private void WgAddServerVerbs(List<Verb>? verbs, ContextMenuPopup popup)
    {
        // Verbs may be null if the server does not think we can see the target entity. This **should** not happen.
        if (verbs == null)
        {
            _wgSections.Clear();
            _context.WgClear(popup.MenuBody);
            _context.AddElement(popup, new ContextMenuElement(Loc.GetString("verb-system-null-server-response")));
            return;
        }

        // The client's own verb stays when both sides have it, so a row that is on show keeps its verb.
        var late = new List<Verb>();
        foreach (var verb in verbs)
        {
            if (CurrentVerbs.Add(verb))
                late.Add(verb);
        }

        var shown = _wgSections.Count > 0 && !_wgSections[0].Heading.Disposed;

        // Nothing new. What an earlier answer to this menu brought still counts for the next one.
        if (late.Count == 0 && shown)
        {
            WgLearnRoom(new Dictionary<string, List<WgItem>>());
            WgSettle(popup);
            return;
        }

        late.Sort();

        // Nothing was on show, or somebody put a line of their own in: fill it as if it were opened now.
        if (!shown)
        {
            _context.WgClear(popup.MenuBody);
            WgFillMenu(popup, keepRoom: false);
            WgLearnRoom(WgCollect(late, Array.Empty<VerbCategory>()));
            popup.WgFindPlace();
        }
        else
        {
            WgAddLate(popup, late);
        }

        WgSearchLate(popup, late);
        popup.InvalidateMeasure();
    }

    /// <summary>
    /// Adds late rows at their fixed places, so a menu looks the same however late the server was. The row somebody is at
    /// stays where it is on the screen if there is space, and rows that did move take no press for a moment.
    /// </summary>
    private void WgAddLate(ContextMenuPopup popup, List<Verb> late)
    {
        var before = popup.RowOffsets();
        var held = popup.RowInUse();
        var dropped = WgBindQuick();
        WgBindStaffRows(popup, late, before, ref held);
        WgAddToSubMenus(late);

        var items = WgCollect(late.Concat(dropped).Distinct(), Array.Empty<VerbCategory>());
        foreach (var list in items.Values)
        {
            list.RemoveAll(item => item.Category != null && _wgCategories.ContainsKey(item.Category.Text));
        }

        WgLearnRoom(items);
        foreach (var group in _wgVerbs.Groups)
        {
            if (!items.TryGetValue(group.ID, out var rows) || rows.Count == 0)
                continue;

            var section = _wgSections.Find(section => section.Group == group) ?? WgAddSection(popup, group);
            foreach (var item in WgSort(rows))
            {
                WgAddItem(popup, section, item);
            }
        }

        WgDropRoom(popup);
        WgKeepStill(popup, held, before);
    }

    /// <summary>Gives up the room that is left, while the row somebody is at stays where it is.</summary>
    private void WgSettle(ContextMenuPopup popup)
    {
        var before = popup.RowOffsets();
        var held = popup.RowInUse();
        WgDropRoom(popup);
        WgKeepStill(popup, held, before);
        popup.InvalidateMeasure();
    }

    /// <summary>Holds a row in its place on the screen, and makes the rows that moved wait like late ones.</summary>
    private void WgKeepStill(ContextMenuPopup menu, Control? held, Dictionary<Control, float> before)
    {
        var after = menu.RowOffsets();
        var up = menu.HoldRow(held, before, after);
        if (held == null)
            menu.WgFindPlace();

        foreach (var (row, was) in before)
        {
            if (row is ContextMenuElement element && after.TryGetValue(row, out var now) && MathF.Abs(now - was - up) > 0.5f)
                element.WgReadyAt = _context.WgNewRowsReadyAt;
        }
    }

    /// <summary>Takes away all room that nothing went into, and the headings that stayed empty.</summary>
    private void WgDropRoom(ContextMenuPopup popup)
    {
        _wgRoomUntil = null;
        foreach (var section in _wgSections)
        {
            foreach (var room in section.Room)
            {
                room.Orphan();
            }

            section.Room.Clear();
            if (!section.Heading.Shown)
                section.Heading.Orphan();
        }

        _wgSections.RemoveAll(section => !section.Heading.Shown);
    }

    /// <summary>Turns greyed staff actions on where they stand. The new row takes over the place of the greyed one.</summary>
    private void WgBindStaffRows(ContextMenuPopup popup, List<Verb> late, Dictionary<Control, float> offsets, ref Control? held)
    {
        foreach (var (id, old) in _wgStaffRows.ToArray())
        {
            if (old.Verb != null || !_wgPrototypes.TryIndex<WGVerbEntryPrototype>(id, out var entry))
                continue;

            var verb = late.Find(verb => _wgVerbs.Matches(entry, verb));
            if (verb == null)
                continue;

            _wgAbove.Add(verb);
            var element = WgMakeStaffRow(entry, verb);
            element.SetHeight = ContextMenuElement.ElementHeight;
            _context.WgAddElement(popup, popup.MenuBody, element, old.GetPositionInParent());
            foreach (var section in _wgSections)
            {
                if (section.Head == old)
                    section.Head = element;
            }

            if (offsets.Remove(old, out var offset))
                offsets[element] = offset;
            if (held == old)
                held = element;
            if (_wgSelected == old)
                WgSelect(popup, element);
            _context.WgRemove(old);
        }
    }

    /// <summary>
    /// Adds late verbs to the submenus that were already made, at their places. One that wasn't made yet finds them when it
    /// is, and an open one stays open.
    /// </summary>
    private void WgAddToSubMenus(List<Verb> late)
    {
        var tricks = new List<Verb>();
        var known = new HashSet<string>(_wgCategories.Keys);
        foreach (var verb in late)
        {
            if (verb.Category == null)
                continue;

            WgDelayOnlyVerb(verb.Category);
            if (WgIsTrick(verb))
            {
                tricks.Add(verb);
                continue;
            }

            WgAddToSubMenu(verb, verb.Category, known);
        }

        if (tricks.Count > 0
            && _wgCategories.TryGetValue(VerbCategory.Smite.Text, out var row)
            && row.MadeSubMenu is { Disposed: false } menu)
        {
            var before = menu.RowOffsets();
            var held = menu.RowInUse();
            WgAddTricks(menu, tricks);
            WgKeepStill(menu, held, before);
            WgSearchLate(menu, tricks);
        }
    }

    /// <summary>Pressing a category with one verb runs that verb, so a late one that is alone in it delays the category too.</summary>
    private void WgDelayOnlyVerb(VerbCategory category)
    {
        var tricks = WgIsTricks(category);
        if (_wgCategories.TryGetValue(category.Text, out var row)
            && CurrentVerbs.Count(verb => tricks ? WgIsTrick(verb) : verb.Category?.Text == category.Text) == 1)
        {
            row.WgReadyAt = _context.WgNewRowsReadyAt;
        }
    }

    private void WgAddToSubMenu(Verb verb, VerbCategory category, HashSet<string> known)
    {
        // Rows added in this pass have no submenu yet, and will find their verbs by themselves.
        if (_wgCategories.TryGetValue(category.Text, out var row))
        {
            if (!known.Contains(category.Text) || row.MadeSubMenu is not { Disposed: false } menu)
                return;

            var before = menu.RowOffsets();
            var held = menu.RowInUse();
            var element = WgMakeCategoryVerb(category, verb, WgDrawsIcons(category));
            if (category.Columns > 1)
                _context.AddElement(menu, element); // icons side by side would all shift
            else
                WgInsertVerb(menu, verb, element, (a, b) => a.CompareTo(b));
            WgKeepStill(menu, held, before);
            return;
        }

        // A nested category that is new: its row goes into the first category above it that is already open.
        for (var child = category; child.Parent is { } parent; child = parent)
        {
            if (!_wgCategories.TryGetValue(parent.Text, out var above))
                continue;

            if (above.MadeSubMenu is { Disposed: false } open)
                WgAddVerbCategory(child, open);
            return;
        }
    }

    /// <summary>Remembers how many rows came late, to keep room for them the next time.</summary>
    private void WgLearnRoom(Dictionary<string, List<WgItem>> items)
    {
        if (_wgRoomKey.Length == 0)
            return;

        if (_wgRooms.Count >= WgMaxRoomKeys && !_wgRooms.ContainsKey(_wgRoomKey))
            _wgRooms.Clear();

        foreach (var (group, rows) in items)
        {
            if (rows.Count > 0)
                _wgLateRows[group] = Math.Min(_wgLateRows.GetValueOrDefault(group) + rows.Count, WgMaxRoom);
        }

        _wgRooms[_wgRoomKey] = new Dictionary<string, int>(_wgLateRows);
    }
}
