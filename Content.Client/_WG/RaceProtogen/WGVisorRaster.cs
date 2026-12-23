using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceProtogen.Visor;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.RaceProtogen;

/// <summary>
/// A visor in one mood as pixels: for each frame a sheet of the four facings with what is lit like the body, and one with
/// what glows. A pixel is half a pixel of the body.
/// </summary>
public sealed class WGVisorPicture
{
    public readonly List<byte[]> Lit = new();
    public readonly List<byte[]> Glow = new();

    /// <summary>How long each frame shows, in seconds.</summary>
    public readonly List<float> Delays = new();
}

/// <summary>
/// Draws a <see cref="WGVisorDesign"/> in one mood. Everything a frame shares is worked out once, and the frames are only
/// drawn when a visor changes.
/// </summary>
public sealed class WGVisorRaster
{
    /// <summary>The width and height of a facing. It covers 16 pixels of the body, from 8 left of the sprite's edge and its top.</summary>
    public const int Size = 32;

    // Where the visor sits on the Protogen's head, in half pixels. The sides are drawn facing east and mirrored for west.
    private const float FrontX = 15, FrontY = 14, HalfWidth = 7, HalfHeight = 6;
    private const float Tip = 28, SideY = 15, SideHalfHeight = 7, SideLength = 14;

    private const int South = 0, East = 2, West = 3;

    // The idle animation has eight steps. A blink cuts the end off one of them.
    private const int Steps = 8, BlinkStep = 5;
    private const float StepTime = 0.6f, BlinkTime = 0.15f, OpenTime = 4.2f;

    private readonly IPrototypeManager _prototypes;
    private readonly WGVisorDesign _design;
    private readonly WGVisorHeadPrototype _head;
    private readonly WGVisorOutlinePrototype? _outline;

    private WGVisorRaster(WGVisorDesign design, WGVisorHeadPrototype head, IPrototypeManager prototypes)
    {
        _design = design;
        _head = head;
        _prototypes = prototypes;
        prototypes.TryIndex<WGVisorOutlinePrototype>(design.Outline, out _outline);
    }

    /// <summary>Draws a mood of a visor.</summary>
    /// <param name="still">One frame only, for reduced motion.</param>
    public static WGVisorPicture Draw(
        WGVisorDesign design,
        WGVisorMoodPrototype mood,
        WGVisorHeadPrototype head,
        IPrototypeManager prototypes,
        bool still)
    {
        return new WGVisorRaster(design, head, prototypes).Draw(mood, still);
    }

    /// <summary>A pixel of the screen: where it goes and where on the face it is.</summary>
    private readonly record struct Spot(int Index, int Facing, float Across, float Down, float Row, Color Color, bool Rim);

    /// <summary>A moment of the animation. A phase of -1 is a visor at rest.</summary>
    private readonly record struct Moment(float Time, float Phase, bool Closed);

    /// <summary>A part of the face with its glyphs, ready to draw.</summary>
    private readonly record struct Drawn(WGVisorPart Part, List<string> Left, List<string> Right, Color Color, bool Blinks);

    private WGVisorPicture Draw(WGVisorMoodPrototype mood, bool still)
    {
        var face = _design.FaceOf(mood, _prototypes);
        var parts = Parts(face, mood);
        var spots = new List<Spot>();
        foreach (var facing in new[] { South, East, West })
        {
            AddSpots(spots, facing, Dimmed(face.Screen ?? _design.Screen, mood.Dim));
        }

        var picture = new WGVisorPicture();
        // A dark visor doesn't move.
        foreach (var moment in Moments(still || mood.Dim < 1f))
        {
            var lit = new byte[BodyRigRules.SheetBytes(Size)];
            var glow = new byte[lit.Length];
            foreach (var spot in spots)
            {
                var (color, glows) = Paint(spot, parts, moment);
                var sheet = glows ? glow : lit;
                sheet[spot.Index] = color.RByte;
                sheet[spot.Index + 1] = color.GByte;
                sheet[spot.Index + 2] = color.BByte;
                sheet[spot.Index + 3] = byte.MaxValue;
            }

            picture.Lit.Add(lit);
            picture.Glow.Add(glow);
            picture.Delays.Add(moment.Time);
        }

        return picture;
    }

    private List<Moment> Moments(bool still)
    {
        var moments = new List<Moment>();
        if (still || _design.Idle == WGVisorIdle.None)
        {
            moments.Add(new Moment(OpenTime, -1f, false));
            if (!still && _design.Blink)
                moments.Add(new Moment(BlinkTime, -1f, true));
            return moments;
        }

        for (var i = 0; i < Steps; i++)
        {
            var phase = (float) i / Steps;
            var blinks = _design.Blink && i == BlinkStep;
            moments.Add(new Moment(blinks ? StepTime - BlinkTime : StepTime, phase, false));
            if (blinks)
                moments.Add(new Moment(BlinkTime, phase, true));
        }

        return moments;
    }

    /// <summary>The parts with something to draw, the eyes last so they lie on top.</summary>
    private List<Drawn> Parts(WGVisorFace face, WGVisorMoodPrototype mood)
    {
        var parts = new List<Drawn>();
        var own = _design.MoodColors ? mood.Color ?? _design.Face : _design.Face;
        for (var i = WGVisorFace.PartCount - 1; i >= 0; i--)
        {
            var part = face.Part(i);
            if (!_prototypes.TryIndex<WGVisorGlyphPrototype>(part.Shape, out var left))
                continue;

            var right = !part.Even && _prototypes.TryIndex<WGVisorGlyphPrototype>(part.Other, out var other) ? other : left;
            parts.Add(new Drawn(part, left.Rows, right.Rows, Dimmed(part.Color ?? own, mood.Dim), i == WGVisorFace.Eyes));
        }

        return parts;
    }

    private static Color Dimmed(Color color, float dim)
    {
        return new Color(color.R * dim, color.G * dim, color.B * dim);
    }

    /// <summary>Finds the pixels of the screen in one facing, with everything on them but the face.</summary>
    private void AddSpots(List<Spot> spots, int facing, Color tint)
    {
        if (_outline == null)
            return;

        var inside = new bool[Size * Size];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                if (!OnHead(facing, x, y))
                    continue;

                var at = Place(facing, x, y);
                inside[y * Size + x] = InOutline(_outline, at.Out, at.Row, _design.Tilt);
            }
        }

        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                if (!inside[y * Size + x])
                    continue;

                var place = Place(facing, x, y);
                var rim = AtEdge(inside, x, y, _design.Rim);
                var color = rim ? _design.RimColor : Shaded(tint, facing, place, y);
                spots.Add(new Spot(BodyRigRules.PixelIndex(Size, facing, x, y), facing, place.Across, place.Down, place.Row, color, rim));
            }
        }
    }

    /// <summary>
    /// Where a pixel is on the visor. Across and Down count half pixels from the middle of the face, Out and Row say how far
    /// it is to the edge of the outline, 1 or -1 being on it.
    /// </summary>
    private readonly record struct Position(float Across, float Down, float Out, float Row);

    private Position Place(int facing, int x, int y)
    {
        var width = HalfWidth * _design.Width / 100f;
        var scale = _design.Height / 100f;
        float across, down, along, height;
        if (facing == South)
        {
            across = x + 0.5f - FrontX - _design.Side;
            down = y + 0.5f - FrontY - _design.Drop;
            along = across / width;
            height = HalfHeight * scale;
        }
        else
        {
            // From the side the face starts at the tip of the head and runs back along it. East shows the left half.
            var fromLeft = facing == East ? x : Size - 1 - x;
            var side = facing == East ? -1 : 1;
            var length = SideLength * _design.Wrap / 100f;
            var fromEdge = HeadFront(y) - fromLeft - 0.5f;
            // Half as far as from the front, or it would leave this side of the head altogether.
            var aside = _design.Side / 2f;
            across = side * (Tip - fromLeft - 0.5f) * width / length - aside;
            along = side * fromEdge / length - aside / width;
            height = SideHalfHeight * scale;
            down = y + 0.5f - SideY - _design.Drop - _design.Tilt * (fromEdge / length - 0.5f);
        }

        down -= _design.Curve * 0.35f * (along * along - 0.33f);
        return new Position(across, down, along, down / height);
    }

    /// <summary>Whether a point is within an outline. Both ways run from -1 to 1 over the whole of it.</summary>
    public static bool InOutline(WGVisorOutlinePrototype outline, float along, float row, int tilt)
    {
        if (MathF.Abs(row) > 1f)
            return false;

        var at = (row + 1f) / 2f;
        var width = Between(outline.Rows, at);
        if (width <= 0f)
            return false;

        // Leaning forward makes the top narrower, leaning back the bottom.
        width *= 1f + tilt * 0.03f * row;
        var gap = outline.Gap.Count > 0 ? Between(outline.Gap, at) : 0f;
        return MathF.Abs(along) <= width && MathF.Abs(along) >= gap;
    }

    /// <summary>A value of a list at a point from 0 to 1. A 0 stays one all the way, so an outline ends without a spike.</summary>
    private static float Between(List<float> values, float at)
    {
        if (values.Count == 0)
            return 0f;

        var point = Math.Clamp(at * values.Count - 0.5f, 0f, values.Count - 1);
        var first = (int) point;
        var second = Math.Min(first + 1, values.Count - 1);
        var part = point - first;
        if (values[first] <= 0f || values[second] <= 0f)
            return part < 0.5f ? values[first] : values[second];

        return MathHelper.Lerp(values[first], values[second], part);
    }

    /// <summary>Whether a pixel is on the head or right beside it.</summary>
    private bool OnHead(int facing, int x, int y)
    {
        var rows = facing == South ? _head.Front : _head.Side;
        if (facing == West)
            x = Size - 1 - x;

        return Head(rows, x, y) || Head(rows, x - 1, y) || Head(rows, x + 1, y) || Head(rows, x, y - 1) || Head(rows, x, y + 1);
    }

    private static bool Head(List<string> rows, int x, int y)
    {
        return x >= 0 && y >= 0 && y / 2 < rows.Count && x / 2 < rows[y / 2].Length && rows[y / 2][x / 2] == '#';
    }

    /// <summary>Where the head ends in front, seen from the side, without the steps of its pixels.</summary>
    private float HeadFront(int y)
    {
        var point = (y + 0.5f) / 2f - 0.5f;
        var first = (int) MathF.Floor(point);
        var one = End(first);
        var two = End(first + 1);
        if (one <= 0 && two <= 0)
            return Tip;
        if (one <= 0 || two <= 0)
            return Math.Max(one, two);

        return MathHelper.Lerp(one, two, point - first);

        int End(int row)
        {
            return row >= 0 && row < _head.Side.Count ? (_head.Side[row].LastIndexOf('#') + 1) * 2 : 0;
        }
    }

    /// <summary>Whether something outside is within a number of steps.</summary>
    private static bool AtEdge(bool[] inside, int x, int y, int steps)
    {
        for (var step = 1; step <= steps; step++)
        {
            if (Outside(x - step, y) || Outside(x + step, y) || Outside(x, y - step) || Outside(x, y + step))
                return true;
        }

        return false;

        bool Outside(int px, int py) => px < 0 || py < 0 || px >= Size || py >= Size || !inside[py * Size + px];
    }

    /// <summary>The screen with its scanlines and the light on the glass.</summary>
    private Color Shaded(Color tint, int facing, Position place, int y)
    {
        if (y % 2 == 1)
            tint = Dimmed(tint, 1f - 0.05f * _design.Scanlines);

        var across = facing == South ? place.Out : -MathF.Abs(place.Out);
        var band = across + place.Row * 0.8f;
        return band is > -1f and < -0.72f or > -0.6f and < -0.5f
            ? Color.InterpolateBetween(tint, Color.White, 0.05f * _design.Shine)
            : tint;
    }

    private (Color Color, bool Glows) Paint(Spot spot, List<Drawn> parts, Moment moment)
    {
        if (spot.Rim)
            return (spot.Color, _design.Glow);

        var color = spot.Color;
        var glows = _design.Glow;
        var wave = moment.Phase * MathF.Tau;
        if (_design.Idle == WGVisorIdle.Scan && (int) ((spot.Row + 1f) / 2f * Steps) == (int) MathF.Round(moment.Phase * Steps))
            color = Color.InterpolateBetween(color, _design.Face, 0.25f);

        foreach (var part in parts)
        {
            if (!Covers(part, spot, moment, wave))
                continue;

            color = _design.Idle == WGVisorIdle.Breathe ? Dimmed(part.Color, 0.8f + 0.2f * MathF.Cos(wave)) : part.Color;
            glows = part.Part.Glow || _design.Glow;
        }

        return (color, glows);
    }

    /// <summary>Whether a part of the face has a pixel there.</summary>
    private bool Covers(Drawn drawn, Spot spot, Moment moment, float wave)
    {
        var part = drawn.Part;

        // From the side a pair keeps the width it has from the front, while a mouth runs along the head.
        var stretch = spot.Facing == South ? 1f : SideLength * _design.Wrap / (HalfWidth * _design.Width);
        var step = _design.Pixel / stretch;
        var across = (MathF.Floor(spot.Across / step + 0.001f) + 0.5f) * step;
        var down = (MathF.Floor(spot.Down / _design.Pixel + 0.001f) + 0.5f) * _design.Pixel - part.Drop;
        if (_design.Idle == WGVisorIdle.Bob)
            down -= MathF.Round(MathF.Sin(wave));
        if (_design.Idle == WGVisorIdle.Sway)
            across -= MathF.Round(MathF.Sin(wave));

        across -= part.Side;
        // Closed eyes are a single row of pixels.
        var closed = moment.Closed && drawn.Blinks;
        if (closed && (down < 0f || down >= _design.Pixel))
            return false;

        if (!part.Pair)
            return Has(drawn.Left, across, down, part, false, closed);

        // Both of a pair are looked up from the middle outward, so an even one is even to the pixel.
        var right = across > 0f;
        var outward = (MathF.Abs(across) - part.Spacing) * stretch;
        return Has(right ? drawn.Right : drawn.Left, -outward, down, part, right && !part.Even, closed);
    }

    /// <summary>Whether a glyph has a pixel at a point counted from its middle. Closed, it is a line.</summary>
    private static bool Has(List<string> rows, float across, float down, WGVisorPart part, bool flip, bool closed)
    {
        var size = part.Size / 10f;
        var width = rows[0].Length;
        if (closed)
            return MathF.Abs(across) < width * size / 2f;

        if (part.Turn != 0)
        {
            var (sin, cos) = MathF.SinCos(part.Turn * MathF.PI / 18f);
            (across, down) = (across * cos + down * sin, down * cos - across * sin);
        }

        var x = (int) MathF.Floor(across / size + width / 2f);
        var y = (int) MathF.Floor(down / size + rows.Count / 2f);
        if (x < 0 || y < 0 || x >= width || y >= rows.Count)
            return false;

        return rows[y][flip ? width - 1 - x : x] == '#';
    }
}
