using System.Linq;
using Content.Client._WG.VerbMenu;
using Content.Client.ContextMenu.UI;
using Content.Shared._WG.VerbMenu;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;

namespace Content.Client.Verbs.UI;

// Puts the server's verbs into the open menu. No row on show moves: late rows go into room that was kept for them, or
// below everything else.
public sealed partial class VerbMenuUIController
{
    /// <summary>How long a late row ignores presses, for a press that was meant for what was there before.</summary>
    private static readonly TimeSpan WgLateDelay = TimeSpan.FromSeconds(0.25);

    private const int WgMaxRoom = 10;
    private const int WgMaxRoomKeys = 200;

    /// <summary>How many late rows each heading got the last time, by kind of entity and viewer.</summary>
    private readonly Dictionary<string, Dictionary<string, int>> _wgRooms = new();

    /// <summary>
    ///     Add verbs from the server to <see cref="CurrentVerbs"/> and to the open menu.
    /// </summary>
    public void AddServerVerbs(List<Verb>? verbs, ContextMenuPopup popup)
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

        // The compact menu can have rows without a heading.
        var shown = _wgSections.Count > 0
            ? !_wgSections[0].Heading.Disposed
            : popup.MenuBody.Children.Any(row => row is VerbMenuElement);

        // A second answer with nothing new: there is nothing to add, and nothing to learn from it.
        if (late.Count == 0 && shown)
        {
            WgDropEmptyEnd(popup);
            return;
        }

        late.Sort();

        // Nothing was on show, or somebody put a line of their own in: fill it as if it were opened now.
        if (!shown)
        {
            _context.WgClear(popup.MenuBody);
            FillVerbPopup(popup, keepRoom: false);
            WgLearnRoom(WgCollect(late, Array.Empty<VerbCategory>()));
        }
        else
        {
            WgAddLate(popup, late);
        }

        WgSearchLate(popup, late);
        popup.InvalidateMeasure();
    }

    private void WgAddLate(ContextMenuPopup popup, List<Verb> late)
    {
        var dropped = WgBindQuick();
        WgBindStaffRows(popup, late);
        WgAddToSubMenus(late);

        var items = WgCollect(late.Concat(dropped).Distinct(), Array.Empty<VerbCategory>());
        foreach (var list in items.Values)
        {
            list.RemoveAll(item => item.Category != null && _wgCategories.ContainsKey(item.Category.Text));
        }

        WgLearnRoom(items);

        // First the room that was kept, and the end of the last heading: nothing stands below either.
        // The server can answer more than once, so a heading that came late counts like any other once it is on show.
        var last = _wgSections.Count > 0 ? _wgSections[^1] : null;
        var left = new List<(WGVerbGroupPrototype Group, WgItem Item)>();
        foreach (var group in _wgVerbs.Groups)
        {
            if (!items.TryGetValue(group.ID, out var rows))
                continue;

            var section = _wgSections.Find(section => section.Group == group);
            foreach (var item in WgSort(rows))
            {
                if (section is { Room.Count: > 0 })
                    WgFillRoom(popup, section, WgMakeRow(item));
                else if (section != null && last != null && (section == last || last.Group == null))
                    WgAppend(popup, last, WgMakeRow(item)); // without a group it is the one for more actions
                else
                    left.Add((group, item));
            }
        }

        // Then new headings below, and one for what belongs under a heading further up.
        var more = new List<WgItem>();
        foreach (var (group, item) in left)
        {
            var section = _wgSections.Find(section => section.Group == group);
            section ??= WgAddSection(popup, group, Loc.GetString(group.Name), group.Icon);
            if (section != _wgSections[^1])
            {
                more.Add(item);
                continue;
            }

            WgAppend(popup, section, WgMakeRow(item));
        }

        if (more.Count > 0)
        {
            var section = WgAddSection(popup, null, Loc.GetString("wg-verb-menu-more"), "ellipsis");
            foreach (var item in more)
            {
                WgAppend(popup, section, WgMakeRow(item));
            }
        }

        WgDropEmptyEnd(popup);
    }

    /// <summary>Puts a row where room was kept, at exactly the height of that room.</summary>
    private void WgFillRoom(ContextMenuPopup popup, WgSection section, VerbMenuElement element)
    {
        var room = section.Room[0];
        section.Room.RemoveAt(0);
        section.Heading.Shown = true;

        element.SetHeight = ContextMenuElement.ElementHeight;
        element.RectClipContent = true;
        if (element.Verb is { } verb)
            element.ToolTip ??= _wgVerbs.NameOf(verb, _wgVerbs.EntryOf(verb));

        var index = room.GetPositionInParent();
        room.Orphan();
        _context.WgAddElement(popup, popup.MenuBody, element, index);
        if (section.Last == room)
            section.Last = element;
    }

    /// <summary>Takes away room at the very end that nothing went into. Nothing stands below it.</summary>
    private void WgDropEmptyEnd(ContextMenuPopup popup)
    {
        var body = popup.MenuBody;
        while (body.ChildCount > 0)
        {
            var control = body.GetChild(body.ChildCount - 1);
            if (control is not WGVerbMenuRoom && control is not WGVerbMenuHeading { Shown: false })
                break;

            control.Orphan();
            if (control is WGVerbMenuHeading)
                _wgSections.RemoveAll(section => section.Heading == control);
        }

        foreach (var section in _wgSections)
        {
            section.Room.RemoveAll(room => room.Parent == null);
            if (section.Last.Parent == null)
                section.Last = body.GetChild(body.ChildCount - 1);
        }
    }

    /// <summary>Turns greyed staff actions on where they stand.</summary>
    private void WgBindStaffRows(ContextMenuPopup popup, List<Verb> late)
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
                if (section.Last == old)
                    section.Last = element;
            }

            if (_wgSelected == old)
                WgSelect(popup, element);
            _context.WgRemove(old);
        }
    }

    /// <summary>
    /// Adds late verbs to the submenus that were already made, at their end. One that wasn't made yet finds them when it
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
            WgAddTricks(menu, tricks);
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
            if (known.Contains(category.Text) && row.MadeSubMenu is { Disposed: false } menu)
                _context.AddElement(menu, WgMakeCategoryVerb(category, verb, WgDrawsIcons(category)));
            return;
        }

        // A nested category that is new: its row goes into the first category above it that is already open.
        for (var child = category; child.Parent is { } parent; child = parent)
        {
            if (!_wgCategories.TryGetValue(parent.Text, out var above))
                continue;

            if (above.MadeSubMenu is { Disposed: false } open)
                AddVerbCategory(child, open);
            return;
        }
    }

    /// <summary>Remembers how many rows came late, to keep room for them the next time.</summary>
    private void WgLearnRoom(Dictionary<string, List<WgItem>> items)
    {
        if (_wgRoomKey.Length == 0 || items.Count == 0)
            return;

        if (_wgRooms.Count >= WgMaxRoomKeys && !_wgRooms.ContainsKey(_wgRoomKey))
            _wgRooms.Clear();

        var room = new Dictionary<string, int>();
        foreach (var (group, rows) in items)
        {
            if (rows.Count > 0)
                room[group] = Math.Min(rows.Count, WgMaxRoom);
        }

        _wgRooms[_wgRoomKey] = room;
    }
}
