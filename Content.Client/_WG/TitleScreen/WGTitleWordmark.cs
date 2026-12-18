using System.Numerics;
using Content.Shared._WG.TitleScreen;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.TitleScreen;

/// <summary>The lobby title as pixel art, drawn at whole-pixel scales, with every letter its own button.</summary>
/// <remarks>
/// The art is its style box's texture. It shows only for Wolfgate's own name on a skin that has the art, and hides the
/// text title while it does. The letter under the pointer brightens; a click dips it and sets off
/// <see cref="OnLetterPressed"/>. Under reduced motion letters brighten but don't move.
/// </remarks>
public sealed class WGTitleWordmark : PanelContainer
{
    /// <summary>Screen pixels per texture pixel at 100% UI scale.</summary>
    public const int BaseScale = 3;

    /// <summary>Seconds a clicked letter takes to fade back.</summary>
    private const float FlareSeconds = 0.6f;

    /// <summary>How fast a letter lights up and dims as the pointer comes and goes, in strength per second.</summary>
    private const float HoverSpeed = 8f;

    [Dependency] private IConfigurationManager _cfg = default!;

    private readonly float[] _hover = new float[WGWordmarkLetters.Count];
    private readonly float[] _flare = new float[WGWordmarkLetters.Count];
    private string _title = string.Empty;
    private int? _over;
    private int? _held;

    /// <summary>The text title, shown whenever the art isn't.</summary>
    public Control? Fallback { get; set; }

    /// <summary>A letter was clicked; gives its place in the word, from 0.</summary>
    public event Action<int>? OnLetterPressed;

    /// <summary>The server's cleaned name.</summary>
    public string Title
    {
        get => _title;
        set
        {
            _title = value;
            Refresh();
        }
    }

    /// <summary>Whether the skin has the art.</summary>
    public bool HasArt => Art != null;

    /// <summary>Whether the art is showing in place of the text title.</summary>
    public bool Showing { get; private set; }

    private Texture? Art => GetStyleBox() is StyleBoxTexture { Texture: { } texture } ? texture : null;

    /// <summary>Whole screen pixels per texture pixel at the current UI scale.</summary>
    private int PixelScale => Math.Max(1, (int) MathF.Round(BaseScale * UIScale));

    /// <summary>A title that takes the pointer, since its letters are buttons.</summary>
    public WGTitleWordmark()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Stop;
        DefaultCursorShape = CursorShape.Hand;
    }

    /// <summary>The letter at a point in this control, in UI units, or null when there is none.</summary>
    public int? LetterAt(Vector2 position)
    {
        if (!Showing || Art is not { } art)
            return null;

        var scale = PixelScale;
        return WGWordmarkLetters.At((position.X * UIScale - Origin(art, scale).X) / scale);
    }

    /// <summary>Plays a letter's click and tells whoever is listening.</summary>
    public void Press(int letter)
    {
        _flare[letter] = 1f;
        OnLetterPressed?.Invoke(letter);
    }

    protected override void StylePropertiesChanged()
    {
        base.StylePropertiesChanged();
        Refresh();
    }

    protected override void UIScaleChanged()
    {
        base.UIScaleChanged();
        InvalidateMeasure();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        _over = LetterAt(args.RelativePosition);
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _over = null;
        // A release off the title isn't heard here, so leaving lets go too.
        _held = null;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick || LetterAt(args.RelativePosition) is not { } letter)
            return;

        _held = letter;
        Press(letter);
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            _held = null;
    }

    /// <summary>Eases each letter's light towards where the pointer leaves it.</summary>
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        for (var i = 0; i < WGWordmarkLetters.Count; i++)
        {
            _hover[i] = WGGlow.Approach(_hover[i], _over == i ? 1f : 0f, HoverSpeed, args.DeltaSeconds);
            _flare[i] = WGGlow.Approach(_flare[i], 0f, 1f / FlareSeconds, args.DeltaSeconds);
        }
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        if (!Showing || Art is not { } art)
            return Vector2.Zero;

        return new Vector2(art.Width, art.Height) * (PixelScale / UIScale);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        return finalSize;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        // Not base.Draw: the style box holds the art, not a panel to stretch.
        if (!Showing || Art is not { } art)
            return;

        var scale = PixelScale;
        var origin = Origin(art, scale);
        var still = WGGlow.Still(_cfg);
        for (var i = 0; i < WGWordmarkLetters.Count; i++)
        {
            var (left, right) = WGWordmarkLetters.Slice(i);
            // One whole texture pixel, so a held letter stays on the art's grid.
            var dip = _held == i && !still ? scale : 0;
            var at = new Vector2(origin.X + left * scale, origin.Y + dip);
            var rect = UIBox2.FromDimensions(at, new Vector2((right - left) * scale, art.Height * scale));

            // Past white, so the letter itself brightens; past opaque, so its bloom does too.
            var light = 0.14f * _hover[i] + 0.3f * _flare[i] * _flare[i];
            var tint = new Color(1f + light, 1f + light, 1f + light, 1f + 3f * light);
            handle.DrawTextureRectRegion(art, rect, new UIBox2(left, 0, right, art.Height), tint);
        }
    }

    /// <summary>The art's top left corner, centred in the control on whole pixels.</summary>
    private Vector2 Origin(Texture art, int scale)
    {
        var box = PixelSizeBox;
        return new Vector2(
            MathF.Round(box.Left + (box.Width - art.Width * scale) / 2f),
            MathF.Round(box.Top + (box.Height - art.Height * scale) / 2f));
    }

    private void Refresh()
    {
        Showing = HasArt && WGServerName.IsWolfgate(_title);
        if (Fallback != null)
            Fallback.Visible = !Showing;
        InvalidateMeasure();
    }
}
