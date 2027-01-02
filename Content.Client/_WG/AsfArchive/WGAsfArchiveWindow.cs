using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.AsfArchive;
using Content.Shared._WG.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Client._WG.AsfArchive;

/// <summary>The ASF archive: the reports that were kept, those that wait to be accepted and a form to file one.</summary>
public sealed class WGAsfArchiveWindow : DefaultWindow
{
    private const int WaitingTab = 1;

    private readonly WolfgateSkin _skin;
    private readonly BoxContainer _reports;
    private readonly BoxContainer _waiting;
    private readonly ScrollContainer _reportScroll;
    private readonly Label _pageText;
    private readonly Label _count;
    private readonly RichTextLabel _filing;
    private int _page;
    private string _query = "";
    private bool _canFile;

    public event Action<int, string>? Browsed;
    public event Action<string, string>? Filed;
    public event Action<int, bool>? Judged;
    public event Action? LorePressed;

    /// <summary>The controls tests press and fill.</summary>
    public readonly TabContainer Tabs;
    public readonly LineEdit Search;
    public readonly Button Previous;
    public readonly Button Next;
    public readonly Button Lore;
    public readonly LineEdit ReportTitle;
    public readonly TextEdit ReportText;
    public readonly Button FileKey;

    public WGAsfArchiveWindow()
    {
        _skin = WolfgateSkins.Get(IoCManager.Resolve<IConfigurationManager>().GetCVar(WolfgateCVars.UiStyle));
        Title = Loc.GetString("wg-asf-archive-title");
        SetSize = new Vector2(620, 640);
        MinSize = new Vector2(480, 400);

        Tabs = new TabContainer { HorizontalExpand = true, VerticalExpand = true };
        Contents.AddChild(Tabs);

        // Kept reports.
        var read = Page("wg-asf-archive-tab-reports");
        var top = Row();
        read.AddChild(top);
        Search = new LineEdit
        {
            HorizontalExpand = true,
            PlaceHolder = Loc.GetString("wg-asf-archive-search"),
            IsValid = text => text.Length <= WGArchiveRules.MaxQuery,
        };
        Search.OnTextEntered += _ => Browse(0, Search.Text);
        top.AddChild(Search);
        var find = new Button { Text = Loc.GetString("wg-asf-archive-find") };
        find.OnPressed += _ => Browse(0, Search.Text);
        top.AddChild(find);
        Lore = new Button { Text = Loc.GetString("wg-asf-archive-lore"), Visible = false };
        Lore.OnPressed += _ => LorePressed?.Invoke();
        top.AddChild(Lore);
        (_reportScroll, _reports) = List(read);

        var pages = Row();
        pages.HorizontalAlignment = HAlignment.Center;
        read.AddChild(pages);
        Previous = new Button { Text = Loc.GetString("wg-asf-archive-newer") };
        Previous.OnPressed += _ => Browse(_page - 1, _query);
        pages.AddChild(Previous);
        _pageText = new Label { FontColorOverride = _skin.TextMuted, MinWidth = 100, Align = Label.AlignMode.Center };
        pages.AddChild(_pageText);
        Next = new Button { Text = Loc.GetString("wg-asf-archive-older") };
        Next.OnPressed += _ => Browse(_page + 1, _query);
        pages.AddChild(Next);

        // Waiting reports.
        (_, _waiting) = List(Page("wg-asf-archive-tab-waiting"));

        // The form.
        var file = Page("wg-asf-archive-tab-file");
        _filing = new RichTextLabel { HorizontalExpand = true };
        file.AddChild(_filing);
        ReportTitle = new LineEdit
        {
            PlaceHolder = Loc.GetString("wg-asf-archive-form-title"),
            IsValid = text => text.Length <= WGArchiveRules.MaxTitle,
        };
        ReportTitle.OnTextChanged += _ => UpdateForm();
        file.AddChild(ReportTitle);
        ReportText = new TextEdit { VerticalExpand = true, Placeholder = new Rope.Leaf(Loc.GetString("wg-asf-archive-form-text")) };
        ReportText.OnTextChanged += _ => UpdateForm();
        var paper = new PanelContainer
        {
            VerticalExpand = true,
            PanelOverride = Card(_skin.Glass),
        };
        paper.AddChild(ReportText);
        file.AddChild(paper);
        var bottom = Row();
        file.AddChild(bottom);
        _count = new Label { HorizontalExpand = true, FontColorOverride = _skin.TextMuted };
        bottom.AddChild(_count);
        FileKey = new Button { Text = Loc.GetString("wg-asf-archive-form-file") };
        FileKey.OnPressed += _ => Filed?.Invoke(ReportTitle.Text, Rope.Collapse(ReportText.TextRope));
        bottom.AddChild(FileKey);
        UpdateForm();
    }

    /// <summary>Shows what the server sent. A report being written is left alone until it is filed.</summary>
    public void Show(WGArchivePageMessage state)
    {
        var moved = _page != state.Page || _query != state.Query;
        _page = state.Page;
        _query = state.Query;
        Lore.Visible = state.Lore;

        _reports.RemoveAllChildren();
        foreach (var report in state.Reports)
        {
            _reports.AddChild(Report(report, null));
        }

        if (state.Reports.Count == 0)
        {
            var why = state.Loading ? "wg-asf-archive-loading" : state.Query == "" ? "wg-asf-archive-none" : "wg-asf-archive-not-found";
            _reports.AddChild(Text(Loc.GetString(why), _skin.TextMuted));
        }

        if (moved)
            _reportScroll.VScrollTarget = 0;
        _pageText.Text = Loc.GetString("wg-asf-archive-page", ("page", state.Page + 1), ("pages", state.Pages));
        Previous.Disabled = state.Page <= 0;
        Next.Disabled = state.Page + 1 >= state.Pages;

        _waiting.RemoveAllChildren();
        _waiting.AddChild(Text(Loc.GetString(state.Member ? "wg-asf-archive-waiting-member" : "wg-asf-archive-waiting-other"), _skin.TextMuted));
        foreach (var report in state.Waiting)
        {
            _waiting.AddChild(Report(report, state));
        }

        TabContainer.SetTabTitle(Tabs.GetChild(WaitingTab), state.Waiting.Count == 0
            ? Loc.GetString("wg-asf-archive-tab-waiting")
            : Loc.GetString("wg-asf-archive-tab-waiting-count", ("count", state.Waiting.Count)));

        if (_canFile && !state.CanFile)
        {
            ReportTitle.Text = "";
            ReportText.TextRope = Rope.Leaf.Empty;
        }

        _canFile = state.CanFile;
        _filing.SetMessage(Loc.GetString(state.CanFile ? "wg-asf-archive-form-tip" : "wg-asf-archive-form-done"), _skin.TextMuted);
        ReportTitle.Editable = state.CanFile;
        ReportText.Editable = state.CanFile;
        UpdateForm();
    }

    private void Browse(int page, string query) => Browsed?.Invoke(page, query);

    private void UpdateForm()
    {
        var length = Rope.Collapse(ReportText.TextRope).Trim().Length;
        _count.Text = Loc.GetString("wg-asf-archive-form-count", ("count", length), ("max", WGArchiveRules.MaxText));
        _count.FontColorOverride = length > WGArchiveRules.MaxText ? _skin.Danger : _skin.TextMuted;
        FileKey.Disabled = !_canFile || length is 0 or > WGArchiveRules.MaxText || string.IsNullOrWhiteSpace(ReportTitle.Text);
    }

    /// <summary>One report as a card; a waiting one also gets what the viewer can do about it.</summary>
    private Control Report(WGArchiveReport report, WGArchivePageMessage? waiting)
    {
        var card = new PanelContainer { PanelOverride = Card(_skin.GlassRaised), HorizontalExpand = true };
        var column = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
        card.AddChild(column);
        column.AddChild(Text(report.Title, _skin.Accent));
        column.AddChild(Text(Loc.GetString("wg-asf-archive-by", ("author", report.Author), ("round", report.Round)), _skin.TextMuted));
        column.AddChild(Text(report.Text, _skin.Text));
        if (waiting == null)
            return card;

        if (waiting.Own.Contains(report.Id))
        {
            column.AddChild(Text(Loc.GetString("wg-asf-archive-own-waits"), _skin.Caution));
            return card;
        }

        var keys = Row();
        keys.HorizontalAlignment = HAlignment.Right;
        column.AddChild(keys);
        var refuse = new WGWarnButton { Text = Loc.GetString("wg-asf-archive-turn-down"), Warning = Loc.GetString("wg-asf-archive-turn-down-warning") };
        refuse.OnConfirmed += _ => Judged?.Invoke(report.Id, false);
        keys.AddChild(refuse);
        var accept = new Button { Text = Loc.GetString("wg-asf-archive-accept") };
        accept.OnPressed += _ => Judged?.Invoke(report.Id, true);
        keys.AddChild(accept);
        return card;
    }

    private BoxContainer Page(LocId title)
    {
        var page = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8, Margin = new Thickness(8) };
        Tabs.AddChild(page);
        TabContainer.SetTabTitle(page, Loc.GetString(title));
        return page;
    }

    private static (ScrollContainer, BoxContainer) List(BoxContainer page)
    {
        var scroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        var list = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            HorizontalExpand = true,
            Margin = new Thickness(0, 0, 6, 0),
        };
        scroll.AddChild(list);
        page.AddChild(scroll);
        return (scroll, list);
    }

    private static BoxContainer Row() => new() { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };

    /// <summary>A player's words, which are shown as they are and never read as markup.</summary>
    private static RichTextLabel Text(string text, Color color)
    {
        var line = new RichTextLabel { HorizontalExpand = true };
        line.SetMessage(text, color);
        return line;
    }

    private StyleBoxFlat Card(Color back) => new()
    {
        BackgroundColor = back,
        BorderColor = _skin.EdgeSoft,
        BorderThickness = new Thickness(1),
        ContentMarginLeftOverride = 8,
        ContentMarginRightOverride = 8,
        ContentMarginTopOverride = 6,
        ContentMarginBottomOverride = 6,
    };
}
