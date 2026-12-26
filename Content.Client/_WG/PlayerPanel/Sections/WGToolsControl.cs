using Content.Client._WG.FontAwesome;
using Content.Client.Stylesheets;
using Content.Shared._WG.PlayerPanel;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PlayerPanel.Sections;

/// <summary>The Tools tab: every staff verb and smite by name, under its group, with a search and a star to pin it.</summary>
public sealed partial class WGToolsControl : WGPlayerPanelSectionControl
{
    [Dependency] private IEntityManager _entMan = default!;

    private const int Columns = 2;

    private readonly LineEdit _search = new() { HorizontalExpand = true };
    private readonly BoxContainer _list = new() { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4, HorizontalExpand = true };
    private readonly List<(Label Heading, GridContainer Grid, List<(BoxContainer Row, WGPlayerPanelTool Tool)> Tools)> _groups = new();
    private readonly RichTextLabel _nothing = Note(Loc.GetString("wg-player-panel-tools-nothing"));

    public override string Id => WGPlayerPanelIds.Tools;

    /// <summary>How many tools the search leaves, for tests.</summary>
    public int ShownTools { get; private set; }

    protected override void Build()
    {
        _search.PlaceHolder = Loc.GetString("wg-player-panel-tools-search");
        _search.OnTextChanged += _ => Narrow();
        AddChild(_search);
        AddChild(_list);
        AddChild(_nothing);
    }

    protected override void Show(WGPlayerPanelData data)
    {
        if (data is not WGPlayerPanelToolsData tools)
            return;

        _list.RemoveAllChildren();
        _groups.Clear();
        if (tools.NoBody)
        {
            _list.AddChild(Note(Loc.GetString("wg-player-panel-tools-no-body")));
            _nothing.Visible = false;
            return;
        }

        var memory = _entMan.System<WGPlayerPanelClientSystem>();
        string? group = null;
        foreach (var tool in tools.Tools)
        {
            if (tool.Group != group)
            {
                group = tool.Group;
                var heading = Heading(group);
                var grid = new GridContainer { Columns = Columns, HorizontalExpand = true, HSeparationOverride = 6, VSeparationOverride = 3 };
                _list.AddChild(heading);
                _list.AddChild(grid);
                _groups.Add((heading, grid, new List<(BoxContainer Row, WGPlayerPanelTool Tool)>()));
            }

            var row = ToolRow(tool, memory);
            var last = _groups[_groups.Count - 1];
            last.Grid.AddChild(row);
            last.Tools.Add((row, tool));
        }

        Narrow();
    }

    /// <summary>Searches as if it had been typed.</summary>
    public void Search(string text)
    {
        _search.Text = text;
        Narrow();
    }

    private BoxContainer ToolRow(WGPlayerPanelTool tool, WGPlayerPanelClientSystem memory)
    {
        var use = MakeButton(
            tool.Name,
            tool.Warns ? Loc.GetString("wg-player-panel-tool-warning", ("tool", tool.Name)) : null,
            confirmed => Run("Use", new WGPlayerPanelTextArgs(tool.Key), confirmed),
            tool.Warns ? "triangle-exclamation" : null,
            tool.Description.Length > 0 ? tool.Description : null);
        use.HorizontalExpand = true;
        use.ClipText = true;
        use.TextAlign = Label.AlignMode.Left;

        var star = new Button { ToolTip = Loc.GetString("wg-player-panel-tools-pin"), Pressed = memory.IsFavorite(tool.Key) };
        star.AddStyleClass(StyleBase.ButtonSquare);
        WGFontAwesome.SetIcon(star.Label, "star", 11);
        star.OnPressed += _ =>
        {
            memory.ToggleFavorite(tool);
            star.Pressed = memory.IsFavorite(tool.Key);
        };

        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 2, HorizontalExpand = true };
        row.AddChild(use);
        row.AddChild(star);
        return row;
    }

    /// <summary>Hides what the search leaves out. A group's name finds the whole group.</summary>
    private void Narrow()
    {
        var search = _search.Text.Trim();
        ShownTools = 0;
        foreach (var (heading, grid, tools) in _groups)
        {
            var all = search.Length == 0 || (heading.Text ?? string.Empty).Contains(search, StringComparison.CurrentCultureIgnoreCase);
            var any = false;
            foreach (var (row, tool) in tools)
            {
                row.Visible = all
                              || tool.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                              || tool.Description.Contains(search, StringComparison.CurrentCultureIgnoreCase);
                any |= row.Visible;
                if (row.Visible)
                    ShownTools++;
            }

            heading.Visible = any;
            grid.Visible = any;
        }

        _nothing.Visible = ShownTools == 0;
    }
}
