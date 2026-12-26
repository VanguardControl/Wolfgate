using Content.Client.Stylesheets;
using Content.Shared._WG.PlayerPanel;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PlayerPanel.Sections;

/// <summary>The header's line about the player, its actions, and the tools the viewer has pinned.</summary>
public sealed partial class WGHeaderControl : WGPlayerPanelSectionControl
{
    [Dependency] private IEntityManager _entMan = default!;

    private readonly Label _line = new() { ClipText = true, HorizontalExpand = true, MouseFilter = MouseFilterMode.Stop };
    private readonly WrapContainer _favorites = Row();
    private WGPlayerPanelClientSystem? _memory;
    private Button? _freeze;
    private Button? _unfreeze;

    public override string Id => WGPlayerPanelIds.Header;

    protected override void Build()
    {
        SeparationOverride = 4;
        _line.AddStyleClass(StyleBase.StyleClassLabelSubText);
        AddChild(_line);

        _freeze = ActionButton("Freeze", "snowflake");
        _unfreeze = ActionButton("Unfreeze", "snowflake");
        _unfreeze.Visible = false;
        AddChild(Row(
            ActionButton("GoTo", "location-arrow"),
            ActionButton("Bring", "hand"),
            ActionButton("Follow", "eye"),
            _freeze,
            _unfreeze,
            ActionButton("AHelp", "comment"),
            ActionButton("SecondChance", "heart-pulse", toolTip: Loc.GetString("wg-player-panel-second-chance-tooltip")),
            ActionButton("Inspect", "magnifying-glass")));
        AddChild(_favorites);

        _memory = _entMan.System<WGPlayerPanelClientSystem>();
        ShowFavorites();
    }

    protected override void ViewChanged()
    {
        ShowFavorites();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        // The system outlives the window, so it is only listened to while the header is shown.
        _memory ??= _entMan.System<WGPlayerPanelClientSystem>();
        _memory.FavoritesChanged += ShowFavorites;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_memory != null)
            _memory.FavoritesChanged -= ShowFavorites;
    }

    protected override void Show(WGPlayerPanelData data)
    {
        if (data is not WGPlayerPanelHeaderData header)
            return;

        var parts = new List<string>();
        Add(parts, header.Job);
        Add(parts, header.Company);
        if (header.State != WGPlayerPanelState.None)
            Add(parts, Loc.GetString($"wg-player-panel-state-{header.State.ToString().ToLowerInvariant()}"));

        Add(parts, header.Place);
        if (header.Ping is { } ping)
            Add(parts, Loc.GetString("wg-player-panel-ping", ("ping", ping)));

        if (header.ConnectedMinutes is { } connected)
            Add(parts, Loc.GetString("wg-player-panel-connected", ("minutes", connected)));

        if (header.IdleMinutes is { } idle)
            Add(parts, Loc.GetString("wg-player-panel-idle", ("minutes", idle)));

        _line.Text = string.Join(" · ", parts);
        _line.ToolTip = _line.Text;

        if (_freeze != null && _unfreeze != null)
        {
            _freeze.Visible = !header.Frozen;
            _unfreeze.Visible = header.Frozen;
        }
    }

    private static void Add(List<string> parts, string text)
    {
        if (text.Length > 0)
            parts.Add(text);
    }

    /// <summary>The pinned tools. They run through the Tools section, which has to be there and fit what is open.</summary>
    private void ShowFavorites()
    {
        _favorites.RemoveAllChildren();
        WGPlayerPanelSectionInfo? tools = null;
        foreach (var section in View.Sections)
        {
            if (section.Id == WGPlayerPanelIds.Tools)
                tools = section;
        }

        _favorites.Visible = false;
        if (_memory == null || tools == null)
            return;

        foreach (var favorite in _memory.Favorites())
        {
            var key = favorite.Key;
            var button = MakeButton(
                favorite.Name,
                favorite.Warns ? Loc.GetString("wg-player-panel-tool-warning", ("tool", favorite.Name)) : null,
                confirmed => RunFor(WGPlayerPanelIds.Tools, "Use", new WGPlayerPanelTextArgs(key), confirmed),
                "star");
            button.Disabled = tools.Blocked != null;
            _favorites.AddChild(button);
            _favorites.Visible = true;
        }
    }
}
