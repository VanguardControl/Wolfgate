using Content.Client._WG.FontAwesome;
using Content.Shared._WG.PlayerPanel;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PlayerPanel.Sections;

/// <summary>The Overview tab: problems, the account, the character and the two full heals.</summary>
public sealed class WGOverviewControl : WGPlayerPanelSectionControl
{
    private readonly BoxContainer _problems = Stack();
    private readonly BoxContainer _account = Stack();
    private readonly BoxContainer _character = Stack();
    private readonly Label _characterHeading = Heading(Loc.GetString("wg-player-panel-heading-character"));

    private readonly Button _secondChance;

    public override string Id => WGPlayerPanelIds.Overview;

    public WGOverviewControl()
    {
        // The header's action, which stands here beside the other full heal as well.
        _secondChance = MakeButton(Loc.GetString("wg-player-panel-second-chance"), null, _ => RunFor(WGPlayerPanelIds.Header, "SecondChance", null, false), "heart-pulse");
    }

    protected override void ViewChanged()
    {
        _secondChance.Disabled = View.Body == null || View.Slot != null;
    }

    protected override void Build()
    {
        AddChild(_problems);

        var account = Stack();
        account.AddChild(Heading(Loc.GetString("wg-player-panel-heading-account")));
        account.AddChild(_account);
        var character = Stack();
        character.AddChild(_characterHeading);
        character.AddChild(_character);
        var columns = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 16, HorizontalExpand = true };
        columns.AddChild(account);
        columns.AddChild(character);
        AddChild(columns);

        AddChild(Heading(Loc.GetString("wg-player-panel-heading-heals")));
        AddChild(Note(Loc.GetString("wg-player-panel-heals-differ")));
        AddChild(Row(
            _secondChance,
            ActionButton("Rejuvenate", "heart-circle-bolt")));
    }

    protected override void Show(WGPlayerPanelData data)
    {
        if (data is not WGPlayerPanelOverviewData overview)
            return;

        _problems.RemoveAllChildren();
        foreach (var problem in overview.Problems)
        {
            _problems.AddChild(Problem(problem));
        }

        Fill(_account, overview.Account);
        Fill(_character, overview.Character);
        _characterHeading.Visible = overview.Character.Count > 0;
    }

    private Control Problem(WGPlayerPanelProblem problem)
    {
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 8, Margin = new Thickness(6, 3), HorizontalExpand = true };
        var icon = WGFontAwesome.Label(problem.Icon, 13);
        icon.AddStyleClass("Caution");
        icon.VerticalAlignment = VAlignment.Center;
        row.AddChild(icon);
        var text = Text(problem.Text);
        text.VerticalAlignment = VAlignment.Center;
        row.AddChild(text);

        if (problem.Ticket)
            row.AddChild(MakeButton(Loc.GetString("wg-player-panel-open-ticket"), null, _ => RunFor(WGPlayerPanelIds.Header, "AHelp", null, false)));
        else if (problem.Tab is { } tab && HasTab(tab))
            row.AddChild(MakeButton(Loc.GetString("wg-player-panel-open-tab"), null, _ => OpenTab(tab)));

        var panel = new PanelContainer { StyleClasses = { "BackgroundDark" }, HorizontalExpand = true };
        panel.AddChild(row);
        return panel;
    }

    private static void Fill(BoxContainer box, List<WGPlayerPanelLine> lines)
    {
        box.RemoveAllChildren();
        foreach (var line in lines)
        {
            box.AddChild(Line(Loc.GetString(line.Name), line.Value));
        }
    }

    private static BoxContainer Stack()
    {
        return new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 3, HorizontalExpand = true };
    }
}
