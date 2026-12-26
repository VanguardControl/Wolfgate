using System;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client._WG.Surgery;

/// <summary>A skin-tinted button that can draw an item icon beside its text and a status badge at the edge.</summary>
public sealed class WGSurgeryButton : Button
{
    private readonly WGSurgeryTheme _theme;
    private readonly StyleBoxTexture _box;
    private bool _selected;
    private bool _positive;
    private bool _ready;

    public Texture? ItemIcon { get; set; }
    public bool ShowCheckBadge { get; set; }
    public Color BadgeColor { get; set; }
    public bool LeftAligned { get; set; }

    public WGSurgeryButton(WGSurgeryTheme theme, string? text = null, bool accent = false)
    {
        _theme = theme;
        _selected = accent;
        _box = theme.ButtonBox(theme.ButtonTanDefault);
        StyleBoxOverride = _box;
        // The global button stylesheet tints buttons through ActualModulateSelf; the local box owns the colour.
        ModulateSelfOverride = Color.White;
        MinHeight = 24;
        Text = text ?? string.Empty;
        Label.FontOverride = theme.Sans(11);
        Label.HorizontalAlignment = HAlignment.Stretch;
        Label.VerticalAlignment = VAlignment.Center;
        Label.MouseFilter = MouseFilterMode.Ignore;
        _ready = true;
        RefreshColors();
    }

    public void SetItemIcon(Texture? texture)
    {
        ItemIcon = texture;
        UpdateLabelMargin();
    }

    public void SetCheckBadge(bool shown, Color color)
    {
        ShowCheckBadge = shown;
        BadgeColor = color;
        UpdateLabelMargin();
    }

    public void SetAccent(bool accent, bool positive = false)
    {
        _selected = accent;
        _positive = accent && positive;
        RefreshColors();
    }

    private void UpdateLabelMargin()
    {
        var left = ItemIcon != null ? 27f : 6f;
        var right = ShowCheckBadge ? 25f : 6f;
        Label.Margin = new Thickness(left, 0, right, 0);
        Label.Align = LeftAligned || ItemIcon != null ? Label.AlignMode.Left : Label.AlignMode.Center;
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        if (_ready)
            RefreshColors();
    }

    private void RefreshColors()
    {
        var selected = _selected;
        if (Disabled)
        {
            _box.Modulate = _theme.ButtonTanDisabled;
            Label.FontColorOverride = _theme.Muted;
        }
        else if (selected && _positive)
        {
            _box.Modulate = DrawMode switch
            {
                DrawModeEnum.Pressed => Color.InterpolateBetween(_theme.ButtonTanPressed, _theme.Good, 0.55f),
                DrawModeEnum.Hover => Color.InterpolateBetween(_theme.ButtonTanHovered, _theme.Good, 0.75f),
                _ => Color.InterpolateBetween(_theme.ButtonTanDefault, _theme.Good, 0.65f),
            };
            Label.FontColorOverride = _theme.ButtonTanText;
        }
        else if (selected)
        {
            _box.Modulate = DrawMode switch
            {
                DrawModeEnum.Pressed => _theme.Accent,
                DrawModeEnum.Hover => Color.InterpolateBetween(_theme.ButtonTanHovered, _theme.Accent, 0.5f),
                _ => Color.InterpolateBetween(_theme.ButtonTanDefault, _theme.Accent, 0.5f),
            };
            Label.FontColorOverride = _theme.ButtonTanText;
        }
        else
        {
            _box.Modulate = DrawMode switch
            {
                DrawModeEnum.Pressed => _theme.ButtonTanPressed,
                DrawModeEnum.Hover => _theme.ButtonTanHovered,
                _ => _theme.ButtonTanDefault,
            };
            Label.FontColorOverride = _theme.ButtonTanText;
        }

        UpdateLabelMargin();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (ItemIcon is { } icon)
        {
            var height = Math.Clamp(PixelSize.Y - 8f, 12f, 22f);
            var width = icon.Width * (height / MathF.Max(1f, icon.Height));
            var x = 6f * UIScale;
            var y = (PixelSize.Y - height) / 2f;
            handle.DrawTextureRect(icon, new UIBox2(x, y, x + width, y + height), Color.White);
        }

        if (ShowCheckBadge)
        {
            var size = Math.Clamp(PixelSize.Y - 12f, 9f, 16f);
            var x = PixelSize.X - 7f * UIScale - size;
            var y = (PixelSize.Y - size) / 2f;
            handle.DrawLine(new Vector2(x + size * 0.12f, y + size * 0.55f),
                new Vector2(x + size * 0.42f, y + size * 0.85f), BadgeColor);
            handle.DrawLine(new Vector2(x + size * 0.42f, y + size * 0.85f),
                new Vector2(x + size * 0.92f, y + size * 0.18f), BadgeColor);
        }
    }
}

/// <summary>A rounded, smoothly animated progress bar in the active Wolfgate skin's textures.</summary>
public sealed class WGSurgeryAnimatedBar : ProgressBar
{
    private readonly StyleBoxTexture _fill;
    private float _current;
    private float _target;
    private float _flash;
    private bool _started;

    public WGSurgeryAnimatedBar(WGSurgeryTheme theme, Color color)
    {
        MinValue = 0f;
        MaxValue = 1f;
        MinHeight = 14;
        HorizontalExpand = true;
        MouseFilter = MouseFilterMode.Ignore;
        BackgroundStyleBoxOverride = theme.BarBackground();
        _fill = theme.BarFill(color);
        ForegroundStyleBoxOverride = _fill;
    }

    public void SetTarget(float value, float max, Color color)
    {
        var target = max <= 0f ? 0f : Math.Clamp(value / max, 0f, 1f);
        if (_started && MathF.Abs(target - _target) > 0.001f)
            _flash = 1f;

        _target = target;
        _fill.Modulate = color;
        if (!_started)
        {
            _started = true;
            _current = target;
            Value = target;
        }
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!_started)
            return;

        var dt = MathF.Min(args.DeltaSeconds, 0.1f);
        if (MathF.Abs(_current - _target) > 0.0005f)
        {
            var blend = 1f - MathF.Exp(-8f * dt);
            _current = MathHelper.Lerp(_current, _target, blend);
            if (MathF.Abs(_current - _target) < 0.001f)
                _current = _target;
            Value = _current;
        }

        if (_flash > 0f)
        {
            _flash = MathF.Max(0f, _flash - dt * 2.5f);
            _fill.Modulate = Color.InterpolateBetween(_fill.Modulate, Color.White, _flash * 0.45f);
        }
    }
}

/// <summary>Small shared builders for surgery UI rows and icons.</summary>
public static class WGSurgeryUi
{
    public static Label Text(WGSurgeryTheme theme, string text, Color color, int size = 11, bool bold = false)
    {
        return new Label
        {
            Text = text,
            FontOverride = bold ? theme.Bold(size) : theme.Sans(size),
            FontColorOverride = color,
            VerticalAlignment = Control.VAlignment.Center,
            ClipText = true,
            MouseFilter = Control.MouseFilterMode.Ignore,
        };
    }

    public static Label Mono(WGSurgeryTheme theme, string text, Color color, int size = 10)
    {
        return new Label
        {
            Text = text,
            FontOverride = theme.Mono(size),
            FontColorOverride = color,
            VerticalAlignment = Control.VAlignment.Center,
            MouseFilter = Control.MouseFilterMode.Ignore,
        };
    }

    public static TextureRect Icon(Robust.Client.GameObjects.SpriteSystem sprites, Robust.Shared.Utility.SpriteSpecifier? specifier, float size)
    {
        var rect = new TextureRect
        {
            Stretch = TextureRect.StretchMode.KeepCentered,
            Texture = sprites.Frame0(specifier ?? new Robust.Shared.Utility.SpriteSpecifier.Rsi(
                new Robust.Shared.Utility.ResPath("/Textures/_Shitmed/Objects/Specific/Medical/Surgery/scalpel.rsi"), "scalpel")),
            MinSize = new Vector2(size, size),
            SetSize = new Vector2(size, size),
            MouseFilter = Control.MouseFilterMode.Ignore,
        };
        if (rect.Texture != null)
            rect.TextureScale = new Vector2(size / MathF.Max(1f, rect.Texture.Width));
        return rect;
    }
}
