using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Spawning;

/// <summary>
/// Shows an entity's <see cref="WGEntityIcon"/>, or a plain texture such as a tile's, as large as fits in the middle of
/// the control.
/// </summary>
public sealed class WGEntityIconRect : Control
{
    private WGEntityIcon? _icon;
    private Texture? _texture;

    /// <summary>The entity icon shown; setting it takes the plain texture away.</summary>
    public WGEntityIcon? Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            _texture = null;
        }
    }

    /// <summary>The plain texture shown; setting it takes the entity icon away.</summary>
    public Texture? Texture
    {
        get => _texture;
        set
        {
            _texture = value;
            _icon = null;
        }
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (_texture is { } texture)
        {
            var scale = Fit(texture.Size);
            handle.DrawTextureRect(texture, Centred(PixelSize / 2f, texture.Size * scale));
            return;
        }

        if (_icon is not { } icon)
            return;

        var pixels = Fit(icon.Bounds.Size);
        var middle = icon.Bounds.Center;
        var old = handle.GetTransform();
        foreach (var layer in icon.Layers)
        {
            // Up is negative on the screen, and so is a counterclockwise turn.
            var offset = layer.Offset - middle;
            var centre = PixelSize / 2f + new Vector2(offset.X, -offset.Y) * pixels;
            var size = layer.Texture.Size * layer.Scale / EyeManager.PixelsPerMeter * pixels;
            if (layer.Rotation == Angle.Zero)
            {
                handle.DrawTextureRect(layer.Texture, Centred(centre, size), layer.Color);
                continue;
            }

            handle.SetTransform(Matrix3x2.CreateRotation((float) -layer.Rotation.Theta) *
                                Matrix3x2.CreateTranslation(centre) * old);
            handle.DrawTextureRect(layer.Texture, Centred(Vector2.Zero, size), layer.Color);
            handle.SetTransform(old);
        }
    }

    private float Fit(Vector2 size)
    {
        return MathF.Min(PixelSize.X / MathF.Max(size.X, 0.01f), PixelSize.Y / MathF.Max(size.Y, 0.01f));
    }

    private static UIBox2 Centred(Vector2 centre, Vector2 size)
    {
        return UIBox2.FromDimensions(centre - size / 2f, size);
    }
}
