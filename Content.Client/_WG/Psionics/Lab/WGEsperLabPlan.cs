using System.Numerics;
using Content.Shared._WG.Psionics.Lab;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Deck = Content.Client._WG.CombatConsole.WGInstrumentTheme;

namespace Content.Client._WG.Psionics.Lab;

/// <summary>What stands on a tile of the room, as far as the plan draws it.</summary>
public enum WGEsperLabCell : byte
{
    Floor,
    Wall,
    Glass,
    Door,
}

/// <summary>
/// The lab seen from above, as the console knows it: its walls, its machines and their state, and the subject. Pointing
/// at a mark names it and says what it is doing.
/// </summary>
public sealed class WGEsperLabPlan : Control
{
    private static readonly Color Back = Color.FromHex("#0E0F19");
    private static readonly Color Floor = Color.FromHex("#1A1C2E");
    private static readonly Color Grid = Color.FromHex("#26293F");
    private static readonly Color Wall = Color.FromHex("#4A5273");
    private static readonly Color Edge = Color.FromHex("#515978");
    private static readonly Color Dim = Color.FromHex("#98A3C4");
    private static readonly Color Cyan = Color.FromHex("#8CE6FD");
    private static readonly Color Gold = Color.FromHex("#F5C579");
    private static readonly Color Orange = Color.FromHex("#FF8E5C");
    private static readonly Color Green = Color.FromHex("#35B8B0");
    private static readonly Color Rose = Color.FromHex("#E0607A");
    private static readonly Color Violet = Color.FromHex("#C9A2F0");
    private static readonly Color White = Color.FromHex("#F3F7FB");

    /// <summary>How near the pointer has to be to a mark to name it, in tiles.</summary>
    private const float Near = 0.8f;

    private const float CalloutWidth = 230f;

    private static readonly Vector2[] Shape = new Vector2[7];

    private readonly List<WGEsperLabMark> _marks = new();
    private readonly Dictionary<Vector2i, WGEsperLabCell> _cells = new();
    private readonly List<(string Text, Color Colour)> _lines = new();
    private readonly Font _font;
    private Vector2 _corner;
    private Vector2? _pointer;
    private string _subject = string.Empty;

    /// <summary>A kind of mark to pick out from the rest, while the legend's entry for it is pointed at.</summary>
    public WGEsperLabDevice? Picked;

    public WGEsperLabPlan(Font font)
    {
        _font = font;
        MinSize = new Vector2(260, 220);
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Stop;
    }

    public void Show(List<WGEsperLabMark> marks, string subject)
    {
        _marks.Clear();
        _marks.AddRange(marks);
        _subject = subject;
    }

    /// <summary>The room round the console: what stands on each tile, and where tile (0, 0)'s corner is from the console.</summary>
    public void ShowRoom(Dictionary<Vector2i, WGEsperLabCell> cells, Vector2 corner)
    {
        _cells.Clear();
        foreach (var (tile, cell) in cells)
        {
            _cells[tile] = cell;
        }

        _corner = corner;
    }

    /// <summary>How many marks of a kind are on the plan.</summary>
    public int Count(WGEsperLabDevice device)
    {
        var count = 0;
        foreach (var mark in _marks)
        {
            if (mark.Device == device)
                count++;
        }

        return count;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        _pointer = args.RelativePosition * UIScale;
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _pointer = null;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var size = (Vector2) PixelSize;
        handle.DrawRect(new UIBox2(Vector2.Zero, size), Back);

        // Fit every machine, and the walls just past the outermost.
        var low = new Vector2(-3f, -3f);
        var high = new Vector2(3f, 3f);
        foreach (var mark in _marks)
        {
            low = Vector2.Min(low, mark.At - new Vector2(2f));
            high = Vector2.Max(high, mark.At + new Vector2(2f));
        }

        var span = high - low;
        var scale = Math.Min(size.X / span.X, size.Y / span.Y);
        var middle = (low + high) / 2f;

        Vector2 At(Vector2 tile)
        {
            var from = (tile - middle) * scale;
            return new Vector2(size.X / 2f + from.X, size.Y / 2f - from.Y);
        }

        foreach (var (tile, cell) in _cells)
        {
            Cell(handle, tile, cell, At(_corner + tile + new Vector2(0.5f)), scale);
        }

        WGEsperLabMark? near = null;
        var number = 0;
        var nearest = Near * scale;
        var nearNumber = 0;
        foreach (var mark in _marks)
        {
            if (mark.Device == WGEsperLabDevice.Plate)
                number++;

            var at = At(mark.At);
            var faded = Picked is { } picked && picked != mark.Device;
            Mark(handle, _font, mark, at, scale, faded ? 0.25f : 1f, mark.Device == WGEsperLabDevice.Plate ? number : 0, Upright(mark), true, UIScale);
            if (Picked == mark.Device)
                handle.DrawCircle(at, scale * 0.75f, White, false);

            if (_pointer is not { } pointer || (at - pointer).Length() is var far && far >= nearest)
                continue;

            nearest = (at - pointer).Length();
            near = mark;
            nearNumber = number;
        }

        if (near is { } found)
        {
            handle.DrawCircle(At(found.At), scale * 0.75f, Cyan, false);
            Describe(found, nearNumber);
            Callout(handle, At(found.At), scale, size);
        }

        handle.DrawRect(new UIBox2(Vector2.Zero, size), Edge, false);
    }

    private void Cell(DrawingHandleScreen handle, Vector2i tile, WGEsperLabCell cell, Vector2 at, float scale)
    {
        var box = UIBox2.FromDimensions(at - new Vector2(scale / 2f), new Vector2(scale));
        switch (cell)
        {
            case WGEsperLabCell.Wall:
                handle.DrawRect(box, Wall);
                break;
            case WGEsperLabCell.Glass:
                handle.DrawRect(box, Floor);
                handle.DrawRect(Bar(at, scale, Upright(tile), 0.16f, 1f), Cyan.WithAlpha(0.55f));
                break;
            default:
                handle.DrawRect(box, Floor);
                handle.DrawRect(box, Grid, false);
                break;
        }
    }

    /// <summary>Whether a door or a pane runs up the plan rather than across it: it has wall above and below.</summary>
    private bool Upright(Vector2i tile)
    {
        return Solid(tile + new Vector2i(0, 1)) && Solid(tile - new Vector2i(0, 1)) && !Solid(tile + new Vector2i(1, 0));
    }

    private bool Upright(WGEsperLabMark mark)
    {
        var tile = mark.At - _corner;
        return Upright(new Vector2i((int) MathF.Floor(tile.X), (int) MathF.Floor(tile.Y)));
    }

    private bool Solid(Vector2i tile)
    {
        return _cells.TryGetValue(tile, out var cell) && cell != WGEsperLabCell.Floor;
    }

    private static UIBox2 Bar(Vector2 at, float scale, bool upright, float thick, float length)
    {
        var half = new Vector2(length, thick) * scale / 2f;
        if (upright)
            half = new Vector2(half.Y, half.X);
        return new UIBox2(at - half, at + half);
    }

    /// <summary>Draws one mark. The legend draws the same marks, so the two can't disagree, but leaves out a vent's reach.</summary>
    public static void Mark(
        DrawingHandleScreen handle,
        Font font,
        WGEsperLabMark mark,
        Vector2 at,
        float scale,
        float fade,
        int number,
        bool upright,
        bool reach,
        float uiScale)
    {
        switch (mark.Device)
        {
            case WGEsperLabDevice.Console:
                // The desk is two tiles wide and its place is the left one's.
                var desk = UIBox2.FromDimensions(at - new Vector2(scale * 0.42f), new Vector2(scale * 1.84f, scale * 0.84f));
                handle.DrawRect(desk, Cyan.WithAlpha(0.18f * fade));
                handle.DrawRect(desk, Cyan.WithAlpha(fade), false);
                handle.DrawRect(UIBox2.FromDimensions(at + new Vector2(scale * 0.05f, -scale * 0.2f), new Vector2(scale * 0.9f, scale * 0.3f)), Cyan.WithAlpha(0.7f * fade));
                break;
            case WGEsperLabDevice.Plate:
                var state = (WGEsperPlateState) mark.State;
                var tint = Tint(mark);
                Hexagon(handle, at, scale * 0.44f, tint.WithAlpha(fade), state == WGEsperPlateState.Idle ? 0.12f * fade : 0.5f * fade);
                if (number > 0)
                {
                    var text = number.ToString();
                    var wide = TextWidth(font, text, uiScale);
                    handle.DrawString(font, at - new Vector2(wide / 2f, font.GetLineHeight(uiScale) / 2f), text, uiScale, White.WithAlpha(fade));
                }

                break;
            case WGEsperLabDevice.Generator:
                // A vent: a square with three slats, and rings while it is jamming.
                var colour = Tint(mark).WithAlpha(fade);
                var vent = UIBox2.FromDimensions(at - new Vector2(scale * 0.34f), new Vector2(scale * 0.68f));
                handle.DrawRect(vent, colour.WithAlpha((mark.State != 0 ? 0.4f : 0.12f) * fade));
                handle.DrawRect(vent, colour, false);
                for (var i = -1; i <= 1; i++)
                    handle.DrawRect(UIBox2.FromDimensions(at + new Vector2(-scale * 0.22f, scale * (0.18f * i - 0.04f)), new Vector2(scale * 0.44f, scale * 0.08f)), colour);
                if (mark.State != 0 && reach)
                {
                    handle.DrawCircle(at, scale * 0.7f, colour.WithAlpha(0.7f * fade), false);
                    handle.DrawCircle(at, scale * 1.05f, colour.WithAlpha(0.35f * fade), false);
                }

                break;
            case WGEsperLabDevice.Door:
                // Shut, a solid bar. Open, only its two posts.
                if (mark.State != 0)
                {
                    handle.DrawRect(Bar(at, scale, upright, 0.34f, 1f), Tint(mark).WithAlpha(fade));
                    break;
                }

                var post = (upright ? new Vector2(0f, 0.38f) : new Vector2(0.38f, 0f)) * scale;
                handle.DrawRect(Bar(at - post, scale, upright, 0.34f, 0.22f), Tint(mark).WithAlpha(fade));
                handle.DrawRect(Bar(at + post, scale, upright, 0.34f, 0.22f), Tint(mark).WithAlpha(fade));
                break;
            case WGEsperLabDevice.Lamp:
                // A small sun: a dot with four rays, or an empty dot when it is off.
                var lit = (WGEsperLabLights) mark.State != WGEsperLabLights.Off;
                var lamp = Tint(mark).WithAlpha(fade);
                handle.DrawCircle(at, scale * 0.13f, lamp, lit);
                if (!lit)
                    break;

                for (var i = 0; i < 4; i++)
                {
                    var ray = new Vector2(MathF.Cos(MathF.PI / 4f + i * MathF.PI / 2f), MathF.Sin(MathF.PI / 4f + i * MathF.PI / 2f)) * scale;
                    handle.DrawLine(at + ray * 0.2f, at + ray * 0.34f, lamp);
                }

                break;
            case WGEsperLabDevice.Coil:
                var ring = Tint(mark).WithAlpha(fade);
                handle.DrawCircle(at, scale * 0.42f, ring, false);
                handle.DrawCircle(at, scale * 0.28f, ring, false);
                handle.DrawCircle(at, scale * 0.12f, ring, mark.State != 0);
                break;
            case WGEsperLabDevice.Subject:
                // A person: a head and shoulders.
                handle.DrawCircle(at - new Vector2(0f, scale * 0.16f), scale * 0.16f, White.WithAlpha(fade));
                handle.DrawRect(UIBox2.FromDimensions(at + new Vector2(-scale * 0.26f, scale * 0.04f), new Vector2(scale * 0.52f, scale * 0.26f)), White.WithAlpha(fade));
                break;
        }
    }

    private static Color Tint(WGEsperLabMark mark)
    {
        return mark.Device switch
        {
            WGEsperLabDevice.Plate => (WGEsperPlateState) mark.State switch
            {
                WGEsperPlateState.Armed => Gold,
                WGEsperPlateState.Recording => Green,
                WGEsperPlateState.Interrupted => Rose,
                _ => Dim,
            },
            WGEsperLabDevice.Generator => (WGEsperInterferenceLevel) mark.State switch
            {
                WGEsperInterferenceLevel.Dampen => Gold,
                WGEsperInterferenceLevel.Suppress => Orange,
                WGEsperInterferenceLevel.Silence => Rose,
                _ => Dim,
            },
            WGEsperLabDevice.Lamp => (WGEsperLabLights) mark.State switch
            {
                WGEsperLabLights.Off => Dim,
                WGEsperLabLights.Emergency => Rose,
                WGEsperLabLights.Low => Violet.WithAlpha(0.6f),
                _ => Violet,
            },
            WGEsperLabDevice.Door => mark.State != 0 ? Rose : Dim,
            WGEsperLabDevice.Coil => mark.State != 0 ? Cyan : Dim,
            WGEsperLabDevice.Subject => White,
            _ => Cyan,
        };
    }

    private static void Hexagon(DrawingHandleScreen handle, Vector2 at, float radius, Color colour, float fill)
    {
        for (var i = 0; i < 7; i++)
        {
            var angle = MathF.PI / 3f * i;
            Shape[i] = at + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, Shape, colour.WithAlpha(fill));
        handle.DrawPrimitives(DrawPrimitiveTopology.LineStrip, Shape, colour);
    }

    /// <summary>What a mark is, what it is doing now, and what it is for.</summary>
    private void Describe(WGEsperLabMark mark, int number)
    {
        _lines.Clear();
        var key = mark.Device.ToString().ToLowerInvariant();
        _lines.Add((Loc.GetString($"wg-esper-plan-name-{key}", ("number", number), ("name", _subject)), White));
        var state = mark.Device switch
        {
            WGEsperLabDevice.Plate => $"wg-esper-plan-plate-{((WGEsperPlateState) mark.State).ToString().ToLowerInvariant()}",
            WGEsperLabDevice.Generator => $"wg-esper-plan-generator-{WGEsperInterference.Key((WGEsperInterferenceLevel) mark.State)}",
            WGEsperLabDevice.Door => mark.State != 0 ? "wg-esper-plan-door-shut" : "wg-esper-plan-door-open",
            WGEsperLabDevice.Lamp => $"wg-esper-plan-lamp-{((WGEsperLabLights) mark.State).ToString().ToLowerInvariant()}",
            WGEsperLabDevice.Coil => mark.State != 0 ? "wg-esper-plan-coil-on" : "wg-esper-plan-coil-off",
            _ => null,
        };
        if (state != null)
            _lines.Add((Loc.GetString(state), Tint(mark)));
        Wrap(Loc.GetString($"wg-esper-plan-use-{key}"), Dim);
    }

    /// <summary>Adds a sentence to the callout over as many lines as it needs.</summary>
    private void Wrap(string text, Color colour)
    {
        var line = string.Empty;
        foreach (var word in text.Split(' '))
        {
            var longer = line.Length == 0 ? word : $"{line} {word}";
            if (line.Length > 0 && TextWidth(_font, longer, UIScale) > CalloutWidth * UIScale)
            {
                _lines.Add((line, colour));
                longer = word;
            }

            line = longer;
        }

        _lines.Add((line, colour));
    }

    private void Callout(DrawingHandleScreen handle, Vector2 at, float scale, Vector2 size)
    {
        var line = _font.GetLineHeight(UIScale);
        var pad = 6f * UIScale;
        var box = new Vector2(0f, _lines.Count * line + pad * 2f);
        foreach (var (text, _) in _lines)
        {
            box.X = MathF.Max(box.X, TextWidth(_font, text, UIScale) + pad * 2f);
        }

        // Above the mark if there is room, else below it, and never off the plan.
        var corner = new Vector2(at.X - box.X / 2f, at.Y - scale * 0.9f - box.Y);
        if (corner.Y < 2f)
            corner.Y = at.Y + scale * 0.9f;
        corner = Vector2.Clamp(corner, new Vector2(2f), Vector2.Max(new Vector2(2f), size - box - new Vector2(2f)));
        handle.DrawRect(UIBox2.FromDimensions(corner, box), Back.WithAlpha(0.96f));
        handle.DrawRect(UIBox2.FromDimensions(corner, box), Cyan, false);
        var spot = corner + new Vector2(pad);
        foreach (var (text, colour) in _lines)
        {
            handle.DrawString(_font, spot, text, UIScale, colour);
            spot.Y += line;
        }
    }

    private static float TextWidth(Font font, string text, float uiScale)
    {
        var width = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            if (font.GetCharMetrics(rune, uiScale) is { } metrics)
                width += metrics.Advance;
        }

        return width;
    }
}

/// <summary>One entry of the plan's legend: the mark itself, its name and how many there are. Pointing at it picks them out.</summary>
public sealed class WGEsperLabPlanKey : Control
{
    private readonly WGEsperLabPlan _plan;
    private readonly WGEsperLabMark _mark;
    private readonly string _name;
    private readonly Font _font;

    public WGEsperLabPlanKey(WGEsperLabPlan plan, Font font, WGEsperLabDevice device, byte state)
    {
        _plan = plan;
        _font = font;
        _mark = new WGEsperLabMark(device, default, state);
        _name = $"wg-esper-plan-key-{device.ToString().ToLowerInvariant()}";
        MinSize = new Vector2(180, 22);
        HorizontalExpand = true;
        MouseFilter = MouseFilterMode.Stop;
        ToolTip = Loc.GetString($"wg-esper-plan-use-{device.ToString().ToLowerInvariant()}");
    }

    protected override void MouseEntered()
    {
        base.MouseEntered();
        _plan.Picked = _mark.Device;
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        if (_plan.Picked == _mark.Device)
            _plan.Picked = null;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var count = _plan.Count(_mark.Device);
        var fade = count > 0 ? 1f : 0.35f;
        var picked = _plan.Picked == _mark.Device;
        if (picked)
            handle.DrawRect(new UIBox2(Vector2.Zero, PixelSize), Deck.Accent.WithAlpha(0.15f));

        var scale = 20f * UIScale;
        var at = new Vector2(16f * UIScale, PixelSize.Y / 2f);
        // The desk is drawn two tiles wide, so it is drawn smaller to fit.
        if (_mark.Device == WGEsperLabDevice.Console)
            WGEsperLabPlan.Mark(handle, _font, _mark, at - new Vector2(scale * 0.3f, 0f), scale * 0.6f, fade, 0, false, false, UIScale);
        else
            WGEsperLabPlan.Mark(handle, _font, _mark, at, scale, fade, 0, false, false, UIScale);

        var line = _font.GetLineHeight(UIScale);
        handle.DrawString(_font, new Vector2(34f * UIScale, (PixelSize.Y - line) / 2f),
            Loc.GetString(_name, ("count", count)), UIScale, (picked ? Deck.Accent : Deck.Cream).WithAlpha(fade));
    }
}
