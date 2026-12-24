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

    public GhostOrbitSettings(GhostOrbitLook look, IConfigurationManager cfg, Action resetPlace)
    {
        PanelOverride = look.Glass;
        var column = GhostOrbitLook.Down(4);
        AddChild(column);

        column.AddChild(Choice(look, cfg, WGGhostMenuCVars.AfterWarp, "wg-ghost-menu-after-warp", AfterWarpNames));
        column.AddChild(Choice(look, cfg, WGGhostMenuCVars.Next, "wg-ghost-menu-next", NextNames));
        column.AddChild(GhostOrbitLook.Key(Loc.GetString("wg-ghost-menu-reset-place"), resetPlace));
    }

    private static BoxContainer Choice(GhostOrbitLook look, IConfigurationManager cfg, CVarDef<int> setting, string name, string[] choices)
    {
        var line = GhostOrbitLook.Down(1);
        var caption = GhostOrbitLook.Text(look.Skin.Text);
        caption.Text = Loc.GetString(name);
        line.AddChild(caption);

        var button = new OptionButton { HorizontalExpand = true };
        for (var i = 0; i < choices.Length; i++)
        {
            button.AddItem(Loc.GetString($"{name}-{choices[i]}"), i);
        }

        button.TrySelectId(cfg.GetCVar(setting));
        button.OnItemSelected += args =>
        {
            button.SelectId(args.Id);
            cfg.SetCVar(setting, args.Id);
            cfg.SaveToFile();
        };
        line.AddChild(button);
        return line;
    }
}
