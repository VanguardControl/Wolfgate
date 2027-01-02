using System.Linq;
using Content.Client._WG.VerbMenu;
using Content.Client.ContextMenu.UI;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Verbs.UI;

// The search of the right-click menu, over the whole menu, and of the list of smites and tricks.
public sealed partial class VerbMenuUIController
{
    private const int WgMaxResults = 40;

    /// <summary>The search fields of submenus, with the verbs each looks through.</summary>
    private readonly Dictionary<ContextMenuPopup, (LineEdit Field, Func<Verb, bool> Verbs)> _wgSubSearches = new();

    /// <summary>The search field of a menu, if it has one.</summary>
    private LineEdit? WgSearchOf(ContextMenuPopup menu)
    {
        if (_wgSubSearches.TryGetValue(menu, out var search))
            return search.Field;

        return menu == OpenMenu && _context.WgParts.Search ? _wgTop?.Search : null;
    }

    /// <summary>Whether a control is one of the open menu's search fields.</summary>
    private bool WgIsSearch(Control control)
    {
        return control == _wgTop?.Search || _wgSubSearches.Values.Any(search => search.Field == control);
    }

    private void WgAddSubSearch(ContextMenuPopup menu, Func<Verb, bool> verbs)
    {
        if (!_context.WgParts.Search)
            return;

        var field = WGVerbMenuTop.MakeSearch();
        field.OnTextChanged += args => WgShowResults(menu, args.Text, verbs);
        menu.Top.AddChild(field);
        _context.WgKeepOpenFrom(field);
        _wgSubSearches[menu] = (field, verbs);
    }

    private void WgForgetSearches()
    {
        _wgSubSearches.Clear();
    }

    private void WgSearch(string text)
    {
        if (OpenMenu is { Disposed: false } menu)
            WgShowResults(menu, text, _ => true);
    }

    /// <summary>Shows what matches in place of the menu's rows, or with an empty text the rows again.</summary>
    private void WgShowResults(ContextMenuPopup menu, string text, Func<Verb, bool> verbs)
    {
        _context.CloseSubMenus(menu);
        WgSelect(menu, null);

        var wanted = text.Trim();
        if (wanted.Length == 0)
        {
            if (menu.ShowsResults)
                _context.WgClear(menu.Results);
            menu.ShowsResults = false;
            return;
        }

        _context.WgClear(menu.Results);
        menu.ShowsResults = true;

        // What starts with the text comes before what only has it somewhere.
        var found = CurrentVerbs
            .Where(verb => verbs(verb) && WgResultRank(verb, wanted) >= 0)
            .OrderBy(verb => WgResultRank(verb, wanted))
            .Take(WgMaxResults)
            .ToList();
        foreach (var verb in found)
        {
            WgAddResult(menu, verb);
        }

        if (found.Count == 0)
        {
            menu.Results.AddChild(new Label
            {
                Text = Loc.GetString("wg-verb-menu-no-results"),
                Margin = new Thickness(8, 6),
                StyleClasses = { WGVerbMenuTop.StyleClassSmall },
            });
            return;
        }

        WgSelectNext(menu, 1);
    }

    /// <summary>Adds late verbs to a search that is on, below what it found so far.</summary>
    private void WgSearchLate(ContextMenuPopup menu, List<Verb> late)
    {
        if (!menu.ShowsResults || WgSearchOf(menu)?.Text.Trim() is not { Length: > 0 } wanted)
            return;

        var verbs = _wgSubSearches.TryGetValue(menu, out var search) ? search.Verbs : null;
        foreach (var verb in late)
        {
            if (menu.Results.ChildCount >= WgMaxResults)
                return;

            if (verbs?.Invoke(verb) == false || WgResultRank(verb, wanted) < 0)
                continue;

            if (menu.Results.ChildCount == 1 && menu.Results.GetChild(0) is Label none)
                none.Orphan();
            WgAddResult(menu, verb);
        }
    }

    private void WgAddResult(ContextMenuPopup menu, Verb verb)
    {
        var element = WgMakeVerbRow(verb);

        // Outside its submenu, "Left" alone wouldn't say that it turns the thing.
        if (verb.Category is { } category && !WgIsTricks(category) && _wgVerbs.EntryOf(verb)?.Name == null)
        {
            var categoryName = _wgVerbs.NameOf(category.Text);
            element.WgSetName(WGVerbMenuSystem.Plain(verb.Text).Length == 0
                ? categoryName
                : Loc.GetString("wg-verb-menu-result", ("category", categoryName), ("action", _wgVerbs.NameOf(verb, null))));
        }

        _context.WgAddElement(menu, menu.Results, element);
    }

    /// <summary>How well a verb matches: 0 starts with it, 1 has it, 2 its category has it, -1 not at all.</summary>
    private int WgResultRank(Verb verb, string wanted)
    {
        var name = _wgVerbs.NameOf(verb, _wgVerbs.EntryOf(verb));
        if (name.StartsWith(wanted, StringComparison.CurrentCultureIgnoreCase))
            return 0;
        if (name.Contains(wanted, StringComparison.CurrentCultureIgnoreCase)
            || WGVerbMenuSystem.Plain(verb.Text).Contains(wanted, StringComparison.CurrentCultureIgnoreCase))
            return 1;

        return verb.Category?.Text.Contains(wanted, StringComparison.CurrentCultureIgnoreCase) == true ? 2 : -1;
    }
}
