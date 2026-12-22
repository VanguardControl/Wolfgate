using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.Proteans;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Proteans;

/// <summary>Body card controls for a Protean's accent colour and puddle look.</summary>
public sealed class WGProteanLookPicker : BoxContainer
{
    public event Action<Color>? OnAccentChanged;
    public event Action<WGProteanPuddle>? OnPuddleChanged;

    private readonly WolfgateColorPicker _accent;
    private readonly OptionButton _puddle;

    public WGProteanLookPicker()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;
        HorizontalExpand = true;

        AddChild(Heading("wg-protean-creator-accent"));
        _accent = new WolfgateColorPicker { ToolTip = Loc.GetString("wg-protean-creator-accent-tooltip") };
        _accent.OnColorChanged += colour => OnAccentChanged?.Invoke(colour);
        AddChild(_accent);

        AddChild(Heading("wg-protean-creator-puddle"));
        _puddle = new OptionButton();
        _puddle.AddItem(Loc.GetString("wg-protean-creator-puddle-slime"), (int) WGProteanPuddle.Slime);
        _puddle.AddItem(Loc.GetString("wg-protean-creator-puddle-spill"), (int) WGProteanPuddle.Spill);
        _puddle.OnItemSelected += args =>
        {
            _puddle.SelectId(args.Id);
            OnPuddleChanged?.Invoke((WGProteanPuddle) args.Id);
        };
        AddChild(_puddle);
    }

    /// <summary>Shows a profile's picks without raising the change events.</summary>
    public void SetLook(Color? accent, WGProteanPuddle puddle)
    {
        _accent.Color = accent ?? WGProteanComponent.DefaultAccent;
        _puddle.SelectId((int) puddle);
    }

    private static Label Heading(string key)
    {
        var label = new Label { Text = Loc.GetString(key) };
        label.AddStyleClass("CreatorFieldLabel");
        return label;
    }
}
