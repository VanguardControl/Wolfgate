using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.PlayerPanel;
using Content.Shared._WG.Wolfden.Panel;

namespace Content.Client._WG.Wolfden.Panel;

/// <summary>Wolfden's tab in the Player Panel: where the player is, and their homes.</summary>
public sealed class WGDenPlayerPanelControl : WGPlayerPanelSectionControl
{
    private readonly WGPanelLines _where = Lines();
    private readonly WGPanelLines _own = Lines();
    private readonly WGPanelLines _shared = Lines();
    private string _shown = string.Empty;

    public override string Id => WGDenPlayerPanelIds.Section;

    /// <summary>How many lines are shown, for tests.</summary>
    public int LineCount => _where.ChildCount + _own.ChildCount + _shared.ChildCount;

    protected override void Build()
    {
        var where = Block(Loc.GetString("wg-den-panel-person-where"),
            ActionButton(WGDenPlayerPanelIds.OpenZone, "eye"),
            ActionButton(WGDenPlayerPanelIds.ToHub, "gem", toolTip: Loc.GetString("wg-den-board-to-hub-help")),
            ActionButton(WGDenPlayerPanelIds.ToHome, "house", toolTip: Loc.GetString("wg-den-board-to-home-help")));
        where.AddChild(_where);
        var own = Block(Loc.GetString("wg-den-panel-own-home"),
            ActionButton(WGDenPlayerPanelIds.OpenHome, "eye"),
            ActionButton(WGDenPlayerPanelIds.MakeHome, "plus", toolTip: Loc.GetString("wg-den-panel-make-home-help")),
            ActionButton(WGDenPlayerPanelIds.NewLand, "seedling", toolTip: Loc.GetString("wg-den-board-anew-help")));
        own.AddChild(_own);
        var shared = Block(Loc.GetString("wg-den-panel-shared-home"), ActionButton(WGDenPlayerPanelIds.OpenShared, "eye"));
        shared.AddChild(_shared);
        AddChild(where);
        AddChild(own);
        AddChild(shared);
    }

    protected override void Show(WGPlayerPanelData data)
    {
        if (data is not WGDenPlayerPanelData den)
            return;

        var where = new List<(string Name, string Value)>();
        if (den.AsleepIn is { } asleep)
            where.Add((Loc.GetString("wg-den-panel-asleep-in"), asleep.Name));
        else
            where.Add((Loc.GetString("wg-den-board-where"), NameOf(den.Zone, "wg-den-board-nowhere")));
        where.Add((Loc.GetString("wg-den-board-heads"), NameOf(den.Head, "wg-den-board-no-home")));
        where.Add((Loc.GetString("wg-den-board-thinks"), den.Thinks.Length > 0 ? den.Thinks : Loc.GetString("wg-den-panel-none")));

        var own = new List<(string Name, string Value)>();
        if (den is { Home: { } home, HomeDetail: { } detail })
        {
            own.Add((Loc.GetString("wg-den-board-home"), home.Name));
            own.Add((Loc.GetString("wg-den-panel-line-state"), WGDenPanelText.State(den.HomeState)));
            own.Add((Loc.GetString("wg-den-board-door"), Loc.GetString($"wg-den-door-{detail.Door.ToString().ToLowerInvariant()}")));
            own.Add((Loc.GetString("wg-den-panel-line-shape"), detail.Shape));
            own.Add((Loc.GetString("wg-den-board-visited"), WGDenPanelText.Ago(detail.Visited)));
            own.Add((Loc.GetString("wg-den-board-due"), detail.Due is { } due ? WGDenPanelText.Due(due) : Loc.GetString("wg-den-panel-never")));
        }
        else
            own.Add((Loc.GetString("wg-den-board-no-home"), string.Empty));

        var shared = new List<(string Name, string Value)>();
        if (den.Shared is { } group)
        {
            shared.Add((Loc.GetString("wg-den-board-home"), group.Name));
            shared.Add((Loc.GetString("wg-den-panel-line-state"), WGDenPanelText.State(den.SharedState)));
            shared.Add((Loc.GetString("wg-den-panel-line-role"), Loc.GetString(den.OwnsShared ? "wg-den-board-owner" : "wg-den-panel-lives-there")));
        }
        else
            shared.Add((Loc.GetString("wg-den-panel-none"), string.Empty));

        // Lines that say the same are left alone.
        var now = string.Join("\n", new List<string> { Join(where), Join(own), Join(shared) });
        if (now == _shown)
            return;

        _shown = now;
        Fill(_where, where);
        Fill(_own, own);
        Fill(_shared, shared);
    }

    private static string Join(List<(string Name, string Value)> lines) => string.Join("\t", lines.ConvertAll(line => $"{line.Name}\t{line.Value}"));

    private static void Fill(WGPanelLines box, List<(string Name, string Value)> lines)
    {
        box.RemoveAllChildren();
        foreach (var (name, value) in lines)
        {
            box.AddChild(Line(name, value));
        }
    }

    private static string NameOf(WGDenZoneLink? zone, string none) => zone?.Name ?? Loc.GetString(none);
}
