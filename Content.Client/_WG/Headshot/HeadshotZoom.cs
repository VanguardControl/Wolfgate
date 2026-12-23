using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared._WG.Headshot;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Headshot;

/// <summary>The full-size headshot that grows out of a small one while it is hovered, and shrinks back after.</summary>
/// <param name="owner">The small headshot. It has to call <see cref="Update"/> each frame, and <see cref="Close"/> when it is hidden or removed.</param>
public sealed class HeadshotZoom(Control owner)
{
    private const float ZoomSeconds = 0.15f;

    private PanelContainer? _panel;
    private TextureRect? _image;

    /// <summary>0 at the small size, 1 at full size.</summary>
    private float _progress;

    public bool IsOpen => _panel != null;

    /// <summary>Moves the zoom on by a frame. A null texture closes it, so one that was disposed is never drawn.</summary>
    public void Update(float seconds, bool hovered, Texture? texture)
    {
        if (texture == null || owner.Root is not { } root)
        {
            Close();
            return;
        }

        var step = seconds / ZoomSeconds;
        _progress = Math.Clamp(_progress + (hovered ? step : -step), 0f, 1f);
        if (_progress <= 0f)
        {
            Close();
            return;
        }

        if (_panel == null)
        {
            _image = new TextureRect { Stretch = TextureRect.StretchMode.Scale };
            _panel = new PanelContainer { MouseFilter = Control.MouseFilterMode.Ignore, Children = { _image } };
            _panel.SetOnlyStyleClass(StyleNano.StyleClassTooltipPanel);
            root.PopupRoot.AddChild(_panel);
        }

        var eased = _progress * _progress * (3f - 2f * _progress);
        _image!.Texture = texture;
        _image.SetSize = Vector2.Lerp(Fit(texture.Size, owner.Size), Fit(texture.Size, new Vector2(HeadshotRules.ImageSize)), eased);
        _panel.Modulate = Color.White.WithAlpha(MathF.Min(1f, eased * 4f));

        // Grow from the small one's centre, kept on screen.
        _panel.Measure(Vector2Helpers.Infinity);
        var size = _panel.DesiredSize;
        var position = owner.GlobalPosition + (owner.Size - size) / 2;
        position = Vector2.Clamp(position, Vector2.Zero, Vector2.Max(Vector2.Zero, root.Size - size));
        LayoutContainer.SetPosition(_panel, position);
    }

    public void Close()
    {
        _progress = 0f;
        _panel?.Orphan();
        _panel = null;
        _image = null;
    }

    /// <summary>The size of an image scaled to fit a box, keeping its aspect ratio.</summary>
    private static Vector2 Fit(Vector2 image, Vector2 box)
    {
        return image * MathF.Min(box.X / image.X, box.Y / image.Y);
    }
}
