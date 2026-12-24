using Content.Shared._WG.Ghost;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._WG.Ghost;

/// <summary>The ghost menu's settings behind its gear, the same ones as in Options > Wolfgate > Interface.</summary>
public sealed class GhostOrbitSettings : PanelContainer
{
    /// <summary>The choices of a setting in order, by the name each has in the locale file.</summary>
    public static readonly string[] AfterWarpNames = { "stay-open", "fold-up", "separate-bar" };
    public static readonly string[] NextNames = { "this-group", "most-watched", "everyone-alive" };

    private readonly IConfigurationManager _cfg;

    /// <summary>The choice of what happens after a warp.</summary>
    public readonly OptionButton AfterWarp;

    /// <summary>The choice of what Next and Previous go through.</summary>
    public readonly OptionButton Next;

    public GhostOrbitSettings(GhostOrbitLook look, IConfigurationManager cfg, Action resetPlace)
    {
        _cfg = cfg;
        PanelOverride = look.Glass;
        var column = GhostOrbitLook.Down(4);
        AddChild(column);

        AfterWarp = Choice(look, column, WGGhostMenuCVars.AfterWarp, "wg-ghost-menu-after-warp", AfterWarpNames);
        Next = Choice(look, column, WGGhostMenuCVars.Next, "wg-ghost-menu-next", NextNames);
        column.AddChild(GhostOrbitLook.Key(Loc.GetString("wg-ghost-menu-reset-place"), resetPlace));
    }

    /// <summary>Shows the settings as they are, also when the options change them.</summary>
    protected override void EnteredTree()
    {
        base.EnteredTree();
        _cfg.OnValueChanged(WGGhostMenuCVars.AfterWarp, OnAfterWarp, true);
        _cfg.OnValueChanged(WGGhostMenuCVars.Next, OnNext, true);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _cfg.UnsubValueChanged(WGGhostMenuCVars.AfterWarp, OnAfterWarp);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.Next, OnNext);
    }

    private void OnAfterWarp(int value) => AfterWarp.TrySelectId(value);

    private void OnNext(int value) => Next.TrySelectId(value);

    private OptionButton Choice(GhostOrbitLook look, BoxContainer column, CVarDef<int> setting, string name, string[] choices)
    {
        var line = GhostOrbitLook.Down(1);
        column.AddChild(line);
        var caption = GhostOrbitLook.Text(look.Skin.Text);
        caption.Text = Loc.GetString(name);
        line.AddChild(caption);

        var button = new OptionButton { HorizontalExpand = true };
        for (var i = 0; i < choices.Length; i++)
        {
            button.AddItem(Loc.GetString($"{name}-{choices[i]}"), i);
        }

        button.OnItemSelected += args =>
        {
            button.SelectId(args.Id);
            _cfg.SetCVar(setting, args.Id);
            _cfg.SaveToFile();
        };
        line.AddChild(button);
        return button;
    }
}
