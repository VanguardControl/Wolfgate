using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.ChatPortraits;

/// <summary>
/// A headshot in a chat line, in a square as tall as the log's text. The square is there before the picture is, so the
/// line doesn't move when it arrives. It looks the picture up as it draws, so one that is gone is never drawn.
/// </summary>
public sealed class WGChatPortrait : Control
{
    private readonly WGChatPortraitSystem _portraits;
    private readonly string _hash;
    private readonly Color _tint;

    public WGChatPortrait(WGChatPortraitSystem portraits, string hash, Color tint)
    {
        _portraits = portraits;
        _hash = hash;
        _tint = tint;
        MouseFilter = MouseFilterMode.Ignore;
        Margin = new Thickness(0, 0, 4, 0);
        // The log hides a line's controls while it is scrolled out of view, and may measure them then.
        ReservesSpace = true;
    }

    /// <summary>The engine adds nothing to a line's height for a taller control, so this stays within one line of text.</summary>
    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var font = Parent != null && Parent.TryGetStyleProperty<Font>("font", out var styled)
            ? styled
            : UserInterfaceManager.ThemeDefaults.DefaultFont;
        return new Vector2(font.GetHeight(UIScale) / UIScale);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (_portraits.Get(_hash) is not { } texture)
            return;

        var size = texture.Size * MathF.Min(PixelWidth / (float) texture.Width, PixelHeight / (float) texture.Height);
        handle.DrawTextureRect(texture, UIBox2.FromDimensions((PixelSize - size) / 2, size), _tint);
    }
}
