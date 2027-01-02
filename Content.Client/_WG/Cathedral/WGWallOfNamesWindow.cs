using System.Linq;
using System.Numerics;
using Robust.Client.UserInterface;
using Content.Client._WG.Remade;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Cathedral;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._WG.Cathedral;

/// <summary>The Wall of Names: this round's dead first, then every name by round, with a search.</summary>
public sealed class WGWallOfNamesWindow : FancyWindow
{
    /// <summary>One line in the Monolith's own script. Its font has only capitals, and W to Z are crosses.</summary>
    private const string Script = "GTKR AVNJ LEPU FTOG RKVA MJ";

    /// <summary>Asks for a page of the Wall, with the search text.</summary>
    public event Action<int, string>? OnPage;

    private readonly BoxContainer _thisRound;
    private readonly BoxContainer _fallen;
    private readonly Label _total;
    private readonly Label _pageLabel;
    private readonly LineEdit _search;
    private readonly Button _prev;
    private readonly Button _next;
    private int _page;
    private int _pages = 1;

    public WGWallOfNamesWindow()
    {
        Title = Loc.GetString("wg-cathedral-wall-title");
        MinSize = new Vector2(540, 640);
        SetSize = new Vector2(540, 680);

        var body = new PanelContainer { VerticalExpand = true, PanelOverride = WGMonolithTheme.Panel(WGMonolithTheme.Stone, WGMonolithTheme.Seam) };
        var column = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(14, 6, 14, 8), SeparationOverride = 5 };
        body.AddChild(column);
        ContentsContainer.AddChild(body);

        column.AddChild(Glyph());
        column.AddChild(Heading(Loc.GetString("wg-cathedral-wall-this-round"), WGMonolithTheme.Ember));
        var roundPanel = new PanelContainer { PanelOverride = WGMonolithTheme.Etched(WGMonolithTheme.Vein) };
        var roundScroll = new ScrollContainer { MinSize = new Vector2(0, 140), HScrollEnabled = false };
        _thisRound = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
        roundScroll.AddChild(_thisRound);
        roundPanel.AddChild(roundScroll);
        column.AddChild(roundPanel);

        var header = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        header.AddChild(Heading(Loc.GetString("wg-cathedral-wall-all"), WGMonolithTheme.Bone));
        header.AddChild(new Control { HorizontalExpand = true });
        _total = new Label { FontColorOverride = WGMonolithTheme.Ash };
        header.AddChild(_total);
        column.AddChild(header);

        var searchRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        _search = new LineEdit { HorizontalExpand = true, PlaceHolder = Loc.GetString("wg-cathedral-wall-search") };
        _search.OnTextEntered += _ => OnPage?.Invoke(0, _search.Text);
        var find = new Button { Text = Loc.GetString("wg-cathedral-wall-find") };
        find.OnPressed += _ => OnPage?.Invoke(0, _search.Text);
        searchRow.AddChild(_search);
        searchRow.AddChild(find);
        column.AddChild(searchRow);

        var fallenPanel = new PanelContainer { VerticalExpand = true, PanelOverride = WGMonolithTheme.Etched(WGMonolithTheme.Seam) };
        var fallenScroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
        _fallen = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 1 };
        fallenScroll.AddChild(_fallen);
        fallenPanel.AddChild(fallenScroll);
        column.AddChild(fallenPanel);

        var pager = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        _prev = new Button { Text = "‹" };
        _prev.OnPressed += _ => OnPage?.Invoke(Math.Max(0, _page - 1), _search.Text);
        _next = new Button { Text = "›" };
        _next.OnPressed += _ => OnPage?.Invoke(Math.Min(_pages - 1, _page + 1), _search.Text);
        _pageLabel = new Label { HorizontalExpand = true, Align = Label.AlignMode.Center, FontColorOverride = WGMonolithTheme.Ash };
        pager.AddChild(_prev);
        pager.AddChild(_pageLabel);
        pager.AddChild(_next);
        column.AddChild(pager);
        column.AddChild(Glyph());
    }

    /// <summary>Shows who has fallen this round.</summary>
    public void Show(WGWallOfNamesState state)
    {
        _thisRound.RemoveAllChildren();
        if (state.ThisRound.Count == 0)
            _thisRound.AddChild(Line(Loc.GetString("wg-cathedral-wall-none-yet"), WGMonolithTheme.Ash));
        foreach (var entry in state.ThisRound)
        {
            _thisRound.AddChild(Line(Loc.GetString("wg-cathedral-wall-line-now", ("name", entry.Name), ("times", Times(entry)), ("cause", entry.Cause), ("fate", Fate(entry)), ("when", entry.When)),
                FateColour(entry, WGMonolithTheme.Ember)));
        }
    }

    /// <summary>Shows one page of everybody who ever has. What is in the search box stays there.</summary>
    public void Show(WGWallOfNamesPage page)
    {
        _page = page.Page;
        _pages = page.Pages;
        _fallen.RemoveAllChildren();
        foreach (var round in page.Names.GroupBy(e => e.Round))
        {
            _fallen.AddChild(Line(Loc.GetString("wg-cathedral-wall-round", ("round", round.Key)), WGMonolithTheme.Vein));
            foreach (var entry in round)
            {
                _fallen.AddChild(Line(Loc.GetString("wg-cathedral-wall-line", ("name", entry.Name), ("times", Times(entry)), ("cause", entry.Cause), ("fate", Fate(entry))),
                    FateColour(entry, WGMonolithTheme.Bone)));
            }
        }

        if (page.Names.Count == 0)
            _fallen.AddChild(Line(Loc.GetString("wg-cathedral-wall-empty"), WGMonolithTheme.Ash));

        _total.Text = Loc.GetString("wg-cathedral-wall-total", ("count", page.Total));
        _pageLabel.Text = Loc.GetString("wg-cathedral-wall-page", ("page", _page + 1), ("pages", _pages));
        _prev.Disabled = _page <= 0;
        _next.Disabled = _page >= _pages - 1;
    }

    private static string Times(WGFallenEntry entry)
    {
        return entry.Deaths > 1 ? Loc.GetString("wg-cathedral-wall-times", ("count", entry.Deaths)) : string.Empty;
    }

    /// <summary>What became of them, after the cause: risen Remade, or gone to the Choir.</summary>
    private static string Fate(WGFallenEntry entry)
    {
        return entry.Fate switch
        {
            WGFate.Remade => Loc.GetString("wg-cathedral-wall-fate-remade"),
            WGFate.Choir => Loc.GetString("wg-cathedral-wall-fate-choir"),
            _ => string.Empty,
        };
    }

    private static Color FateColour(WGFallenEntry entry, Color fell)
    {
        return entry.Fate switch
        {
            WGFate.Remade => WGMonolithTheme.Glow,
            WGFate.Choir => WGMonolithTheme.Vein,
            _ => fell,
        };
    }

    private static Label Glyph()
    {
        return new Label
        {
            Text = Script,
            HorizontalExpand = true,
            Align = Label.AlignMode.Center,
            ClipText = true,
            FontOverride = WGMonolithTheme.Glyphs(IoCManager.Resolve<IResourceCache>(), 14),
            FontColorOverride = WGMonolithTheme.DeadGlyph,
        };
    }

    private static Label Heading(string text, Color colour)
    {
        return new Label { Text = text, FontColorOverride = colour };
    }

    private static Label Line(string text, Color colour)
    {
        return new Label { Text = text, FontColorOverride = colour, ClipText = true, HorizontalExpand = true };
    }
}
