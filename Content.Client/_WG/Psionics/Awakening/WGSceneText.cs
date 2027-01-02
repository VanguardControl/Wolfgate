using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Awakening;

/// <summary>
/// Words laid straight over a picture, with a dark edge to read them by. They are broken into lines of about the same
/// length, so that any text looks set rather than cut off.
/// </summary>
public sealed class WGSceneText : Control
{
    private readonly List<string> _lines = new();
    private string _text = string.Empty;
    private Font _font;
    private float _maxWidth = 400f;
    private float _brokenAt = -1f;

    public Color Colour = Color.White;
    public float Alpha = 1f;

    /// <summary>Which side the lines keep to: 0 the left, 0.5 the middle, 1 the right.</summary>
    public float Side = 0.5f;

    public WGSceneText(Font font)
    {
        _font = font;
        MouseFilter = MouseFilterMode.Ignore;
    }

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value)
                return;

            _text = value;
            Again();
        }
    }

    public Font Font
    {
        get => _font;
        set
        {
            if (_font == value)
                return;

            _font = value;
            Again();
        }
    }

    /// <summary>The longest a line may be.</summary>
    public float LineWidth
    {
        get => _maxWidth;
        set
        {
            if (Math.Abs(_maxWidth - value) < 1f)
                return;

            _maxWidth = value;
            Again();
        }
    }

    private void Again()
    {
        _brokenAt = -1f;
        InvalidateMeasure();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var scale = UIScale;
        if (_brokenAt != scale)
        {
            Break(_maxWidth * scale, scale);
            _brokenAt = scale;
        }

        var wide = 0f;
        foreach (var line in _lines)
        {
            wide = Math.Max(wide, LengthOf(line, scale));
        }

        return new Vector2(MathF.Ceiling(wide) + 2f, _lines.Count * _font.GetLineHeight(scale) + 2f) / scale;
    }

    /// <summary>As few lines as fit, then as narrow as those few allow.</summary>
    private void Break(float room, float scale)
    {
        _lines.Clear();
        if (_text.Length == 0)
            return;

        foreach (var paragraph in _text.Split('\n'))
        {
            var words = paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var widths = new float[words.Length];
            var longest = 0f;
            for (var i = 0; i < words.Length; i++)
            {
                widths[i] = LengthOf(words[i], scale);
                longest = Math.Max(longest, widths[i]);
            }

            var space = LengthOf(" ", scale);
            var count = Fill(words, widths, space, room, null);
            var least = Math.Min(longest, room);
            var most = room;
            for (var i = 0; i < 12 && most - least > 2f; i++)
            {
                var middle = (least + most) / 2f;
                if (Fill(words, widths, space, middle, null) > count)
                    least = middle;
                else
                    most = middle;
            }

            Fill(words, widths, space, most, _lines);
        }
    }

    private static int Fill(string[] words, float[] widths, float space, float room, List<string>? lines)
    {
        var count = 0;
        var first = 0;
        while (first < words.Length)
        {
            var wide = widths[first];
            var next = first + 1;
            while (next < words.Length && wide + space + widths[next] <= room)
            {
                wide += space + widths[next];
                next++;
            }

            lines?.Add(string.Join(' ', words, first, next - first));
            count++;
            first = next;
        }

        return count;
    }

    private float LengthOf(string text, float scale)
    {
        var wide = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            wide += _font.GetCharMetrics(rune, scale)?.Advance ?? 0;
        }

        return wide;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (Alpha <= 0.01f)
            return;

        var y = 0f;
        var edge = Math.Max(1f, MathF.Round(UIScale));
        var dark = Color.Black.WithAlpha(0.62f * Alpha * Alpha);
        foreach (var line in _lines)
        {
            var at = new Vector2(MathF.Round((PixelWidth - LengthOf(line, UIScale)) * Side), y);
            handle.DrawString(_font, at + new Vector2(edge, edge), line, UIScale, dark);
            handle.DrawString(_font, at + new Vector2(-edge, 0f), line, UIScale, dark);
            handle.DrawString(_font, at + new Vector2(0f, -edge), line, UIScale, dark);
            handle.DrawString(_font, at, line, UIScale, Colour.WithAlpha(Colour.A * Alpha));
            y += _font.GetLineHeight(UIScale);
        }
    }
}

/// <summary>Words that do something when they are clicked. They light up under the pointer or the arrow keys.</summary>
public sealed class WGSceneWord : BaseButton
{
    private static readonly Color Quiet = Color.FromHex("#c9d0e2");
    private static readonly Color Lit = Color.White;

    public readonly WGSceneText Words;

    /// <summary>Underlined in the Esper's own colour: the one that goes on.</summary>
    public bool Main;

    /// <summary>Lit by the arrow keys.</summary>
    public bool Marked;

    public Color Own = Color.White;
    public float Alpha = 1f;
    public bool Hot => IsHovered || Marked;

    public WGSceneWord(Font font)
    {
        MouseFilter = MouseFilterMode.Stop;
        Words = new WGSceneText(font) { Margin = new Thickness(10, 5) };
        AddChild(Words);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Words.Colour = Hot || Main ? Lit : Quiet;
        Words.Alpha = Alpha;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (!Main && !Hot)
            return;

        var line = UIBox2.FromDimensions(new Vector2(10f * UIScale, PixelHeight - 5f * UIScale),
            new Vector2(PixelWidth - 20f * UIScale, MathF.Max(1f, MathF.Round(UIScale * (Hot && Main ? 2f : 1f)))));
        handle.DrawRect(line, (Main ? Own : Quiet.WithAlpha(0.5f)).WithAlpha((Main ? 1f : 0.5f) * Alpha));
    }
}
