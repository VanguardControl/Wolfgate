using System.Numerics;
using Content.Client._WG.Humanoid;
using Content.Client._WG.Stylesheets;
using Content.Client.Stylesheets;
using Content.Shared._WG.BodyRig;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>
/// A setting that each of the four views has for itself, as four small pictures with the setting in words under them. A click
/// goes on to the next setting of that view.
/// </summary>
public sealed class StudioFourViews : BoxContainer
{
    /// <summary>The side of a picture.</summary>
    public const float Side = 48;

    private readonly string[] _views;
    private readonly BoxContainer[] _words = new BoxContainer[BodyRigRules.Facings];
    private readonly string[] _settings = new string[BodyRigRules.Facings];
    private readonly bool _long;

    public readonly Button[] Cells = new Button[BodyRigRules.Facings];

    /// <summary>A view's picture was clicked.</summary>
    public event Action<int>? Next;

    /// <param name="width">The width of all four.</param>
    /// <param name="views">What the views are called.</param>
    /// <param name="picture">Makes the picture of a view.</param>
    /// <param name="wide">Whether some settings take two lines to say.</param>
    public StudioFourViews(float width, string[] views, Func<int, Control> picture, bool wide)
    {
        _views = views;
        _long = wide;
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 4;
        for (var f = 0; f < Cells.Length; f++)
        {
            var facing = f;
            var shown = picture(f);
            shown.HorizontalAlignment = HAlignment.Center;
            shown.MouseFilter = MouseFilterMode.Ignore;
            _settings[f] = string.Empty;
            _words[f] = new BoxContainer { HorizontalExpand = true };
            Cells[f] = new Button
            {
                Name = $"Four{f}",
                SetWidth = MathF.Floor((width - SeparationOverride.Value * (Cells.Length - 1)) / Cells.Length),
                Children =
                {
                    new BoxContainer
                    {
                        Orientation = LayoutOrientation.Vertical,
                        SeparationOverride = 0,
                        // The words may use the button's own margins.
                        Margin = new Thickness(-14, 0),
                        Children =
                        {
                            shown,
                            new Label { Text = views[f], Align = Label.AlignMode.Center, StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel } },
                            _words[f],
                        },
                    },
                },
            };
            Cells[f].OnPressed += _ => Next?.Invoke(facing);
            AddChild(Cells[f]);
        }
    }

    /// <summary>What a view is set to, in words.</summary>
    public string Setting(int facing)
    {
        return _settings[facing];
    }

    public void Set(int facing, string setting, string next, string tooltip)
    {
        Cells[facing].ToolTip = Loc.GetString("wg-studio-four-tooltip", ("view", _views[facing]), ("setting", setting), ("next", next), ("about", tooltip));
        if (_settings[facing] == setting)
            return;

        _settings[facing] = setting;
        _words[facing].RemoveAllChildren();
        // In the small font, as the longest have to fit under a picture.
        _words[facing].AddChild(_long
            ? new WolfgateTileCaption(setting, StyleNano.StyleClassLabelSmall) { HorizontalExpand = true }
            : new Label { Text = setting, Align = Label.AlignMode.Center, HorizontalExpand = true, StyleClasses = { StyleNano.StyleClassLabelSmall } });
    }
}
