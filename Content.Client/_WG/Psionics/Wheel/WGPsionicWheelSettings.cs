using System.Numerics;
using Content.Shared._WG.Psionics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Wheel;

/// <summary>The wheel's settings corner: the psion's colour, their floating hands, and whether the tell shows at the screen's edge.</summary>
public sealed partial class WGPsionicWheelSettings : BoxContainer
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>How long the sliders must rest before the colour is sent, so a drag sends one change.</summary>
    private static readonly TimeSpan SendDelay = TimeSpan.FromSeconds(0.4);

    private static readonly Color[] Presets =
    {
        WGPsionics.FieldBlue,
        Color.FromHex("#b48cff"),
        Color.FromHex("#5fe3c0"),
        Color.FromHex("#ffcf6b"),
        Color.FromHex("#ff7fa8"),
        Color.FromHex("#e8eef5"),
    };

    private readonly WGPsionicWheelSystem _system;
    private readonly ColorSelectorSliders _sliders;
    private readonly PanelContainer _swatch;
    private readonly StyleBoxFlat _swatchBox = new();
    private readonly CheckBox _tellVisual;
    private readonly CheckBox _hands;
    private Color _shown;
    private Color? _pending;
    private TimeSpan _pendingAt;

    public WGPsionicWheelSettings(WGPsionicWheelSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        Orientation = LayoutOrientation.Vertical;
        Margin = new Thickness(0, 6, 0, 0);

        var presets = new BoxContainer { Orientation = LayoutOrientation.Horizontal, HorizontalAlignment = HAlignment.Center };
        foreach (var preset in Presets)
        {
            var button = new Button
            {
                MinSize = new Vector2(24, 24),
                ModulateSelfOverride = preset,
                Margin = new Thickness(2, 0, 2, 0),
            };
            button.OnPressed += _ => Choose(preset);
            presets.AddChild(button);
        }

        _swatch = new PanelContainer { PanelOverride = _swatchBox, MinSize = new Vector2(24, 24), Margin = new Thickness(8, 0, 0, 0) };
        presets.AddChild(_swatch);

        _sliders = new ColorSelectorSliders { IsAlphaVisible = false };
        _sliders.OnColorChanged += colour =>
        {
            _swatchBox.BackgroundColor = colour;
            _pending = colour;
            _pendingAt = _timing.RealTime;
        };

        _tellVisual = new CheckBox { Text = Loc.GetString("wg-mind-habit-tell.menu") };
        _tellVisual.OnToggled += args =>
        {
            _cfg.SetCVar(WGPsionicsCVars.TellVisual, args.Pressed);
            _cfg.SaveToFile();
        };

        _hands = new CheckBox
        {
            Text = Loc.GetString("wg-mind-habit-hands.menu"),
            ToolTip = Loc.GetString("wg-mind-habit-hands-tip"),
        };
        _hands.OnToggled += args =>
        {
            _cfg.SetCVar(WGPsionicsCVars.FloatingHands, args.Pressed);
            _cfg.SaveToFile();
        };

        AddChild(new Label { Text = Loc.GetString("wg-psionics-wheel-colour"), HorizontalAlignment = HAlignment.Center });
        AddChild(presets);
        AddChild(_sliders);
        AddChild(_hands);
        AddChild(_tellVisual);
    }

    /// <summary>The corner was just shown: it starts from the psion's colour as it is.</summary>
    public void Opened(WGPsionicWheelView view)
    {
        _pending = null;
        _tellVisual.Pressed = _cfg.GetCVar(WGPsionicsCVars.TellVisual);
        _hands.Pressed = _cfg.GetCVar(WGPsionicsCVars.FloatingHands);
        if (view.Psion is { } psion)
            Show(psion.Colour);
    }

    /// <summary>Sends a colour once the sliders have rested, and follows one chosen in the closed-eye view.</summary>
    public void Update(WGPsionicWheelView view)
    {
        _tellVisual.Pressed = _cfg.GetCVar(WGPsionicsCVars.TellVisual);
        _hands.Pressed = _cfg.GetCVar(WGPsionicsCVars.FloatingHands);
        if (view.Psion is { } now && now.Colour != _shown)
        {
            _shown = now.Colour;
            if (_pending == null)
                Show(now.Colour);
        }

        if (_pending is not { } colour || _timing.RealTime - _pendingAt < SendDelay)
            return;

        _pending = null;
        if (view.Psion is { } psion && psion.Colour == colour.WithAlpha(1f))
            return;

        _system.SetColour(colour);
    }

    private void Choose(Color colour)
    {
        _pending = null;
        _sliders.Color = colour;
        _swatchBox.BackgroundColor = colour;
        _system.SetColour(colour);
    }

    /// <summary>Puts the psion's colour on the sliders without sending it back.</summary>
    private void Show(Color colour)
    {
        _shown = colour;
        _sliders.Color = colour;
        _swatchBox.BackgroundColor = colour;
        _pending = null;
    }
}
