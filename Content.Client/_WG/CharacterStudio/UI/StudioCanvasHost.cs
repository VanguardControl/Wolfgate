using System.Numerics;
using Content.Client._WG.CustomMarkings.UI;
using Robust.Client.UserInterface;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>
/// Shows the canvas in its middle at the largest whole zoom that fits, so every art pixel is the same size. The mouse
/// wheel zooms in from there, at whole zooms too, and the middle button moves what is seen.
/// </summary>
public sealed class StudioCanvasHost : Control
{
    private const float MinSide = 256;

    /// <summary>The largest an art pixel is zoomed to, in screen pixels.</summary>
    private const int MaxCell = 48;

    private readonly CustomMarkingCanvas _canvas;

    /// <summary>The size of an art pixel zoomed in, in screen pixels; 0 for the whole canvas.</summary>
    private int _cell;

    /// <summary>The art pixel in the middle of the view while zoomed in.</summary>
    private Vector2 _middle;

    private int _size;

    /// <summary>The gap between the bar and what it is about.</summary>
    private const float BarGap = 6;

    private Control? _bar;

    /// <summary>What the bar is about, in art pixels.</summary>
    private UIBox2i? _beside;

    /// <summary>The pixels of the art that show something.</summary>
    private bool[,]? _drawn;

    /// <summary>A bar that is kept beside something on the canvas.</summary>
    public Control? Bar
    {
        get => _bar;
        set
        {
            _bar?.Orphan();
            _bar = value;
            if (value != null)
                AddChild(value);
        }
    }

    /// <summary>Shows the whole canvas again.</summary>
    public void Fit()
    {
        _cell = 0;
        InvalidateArrange();
    }

    /// <summary>Puts the bar beside a box on the canvas, or away.</summary>
    /// <param name="drawn">The pixels that show something, which it leaves in sight if there is a place for that.</param>
    public void PlaceBar(UIBox2i? beside, bool[,]? drawn)
    {
        _beside = beside;
        _drawn = drawn;
        if (_bar == null)
            return;

        // Where there is no room for it is only known once it is laid out.
        _bar.Visible = beside != null;
        InvalidateArrange();
    }

    /// <summary>
    /// Where a bar goes that is to be close to a box, all of it inside the view and none of it over the box: over it, under
    /// it, or at its side, whichever hides the least. Null where no side has the room.
    /// </summary>
    /// <param name="hides">How much a bar in some place would hide.</param>
    public static Vector2? BarPlace(Vector2 room, UIBox2 box, Vector2 bar, Func<UIBox2, int>? hides = null)
    {
        if (bar.X > room.X || bar.Y > room.Y)
            return null;

        var across = Math.Clamp(box.Center.X - bar.X / 2, 0, room.X - bar.X);
        var down = Math.Clamp(box.Center.Y - bar.Y / 2, 0, room.Y - bar.Y);
        var high = Math.Clamp(box.Top, 0, room.Y - bar.Y);
        var low = Math.Clamp(box.Bottom - bar.Y, 0, room.Y - bar.Y);
        var (above, under) = (box.Top - BarGap - bar.Y, box.Bottom + BarGap);
        var (right, left) = (box.Right + BarGap, box.Left - BarGap - bar.X);
        Vector2? best = null;
        var least = int.MaxValue;
        foreach (var place in new Vector2[]
                 {
                     new(across, above), new(across, under), new(right, down), new(left, down),
                     new(right, high), new(left, high), new(right, low), new(left, low),
                     new(right, above), new(left, above), new(right, under), new(left, under),
                 })
        {
            if (place.X < 0 || place.Y < 0 || place.X + bar.X > room.X || place.Y + bar.Y > room.Y)
                continue;

            var hidden = hides?.Invoke(UIBox2.FromDimensions(place, bar)) ?? 0;
            if (hidden >= least)
                continue;

            (best, least) = (place, hidden);
        }

        return best;
    }

    public StudioCanvasHost(CustomMarkingCanvas canvas)
    {
        _canvas = canvas;
        _canvas.MinSize = Vector2.Zero;
        _canvas.Panned += Pan;
        HorizontalExpand = true;
        VerticalExpand = true;
        RectClipContent = true;
        // Controls get no wheel otherwise.
        MouseFilter = MouseFilterMode.Pass;
        AddChild(canvas);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _canvas.Measure(availableSize);
        _bar?.Measure(Vector2Helpers.Infinity);
        return new Vector2(MinSide, MinSide);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        // Other art is seen whole again.
        if (_size != _canvas.Size)
            (_size, _cell) = (_canvas.Size, 0);

        var room = finalSize * UIScale;
        var whole = Whole(room);
        if (_cell <= whole)
            _cell = 0;

        var cell = _cell == 0 ? whole : _cell;
        var side = cell * _size;
        var corner = _cell == 0
            ? new Vector2(Corner(room.X, side / 2f), Corner(room.Y, side / 2f))
            : new Vector2(Corner(room.X, _middle.X * cell), Corner(room.Y, _middle.Y * cell));
        _middle = (room / 2 - corner) / cell;

        var size = new Vector2(side, side) / UIScale;
        if (_canvas.SetSize != size)
            _canvas.SetSize = size;

        _canvas.Measure(size);
        _canvas.Arrange(UIBox2.FromDimensions(corner / UIScale, size));
        ArrangeBar(finalSize, corner / UIScale, cell / UIScale);
        return finalSize;

        // Where the canvas starts: in the middle if there is room for all of it, and otherwise with none of the room empty.
        float Corner(float length, float middle)
        {
            return side <= length
                ? MathF.Floor((length - side) / 2)
                : Math.Clamp(MathF.Round(length / 2 - middle), MathF.Ceiling(length) - side, 0);
        }
    }

    private void ArrangeBar(Vector2 room, Vector2 corner, float cell)
    {
        if (_bar is not { Visible: true } bar || _beside is not { } beside)
            return;

        bar.Measure(Vector2Helpers.Infinity);
        var box = new UIBox2(corner + (Vector2) beside.TopLeft * cell, corner + (Vector2) beside.BottomRight * cell);
        // Out of sight rather than over what it is about.
        var place = BarPlace(room, box, bar.DesiredSize, Hides) ?? new Vector2(0, room.Y + BarGap);
        bar.Arrange(UIBox2.FromDimensions(place, bar.DesiredSize));

        int Hides(UIBox2 over)
        {
            var count = 0;
            if (_drawn == null)
                return count;

            var from = (over.TopLeft - corner) / cell;
            var to = (over.BottomRight - corner) / cell;
            for (var y = Math.Max(0, (int) from.Y); y < Math.Min(_drawn.GetLength(1), MathF.Ceiling(to.Y)); y++)
            {
                for (var x = Math.Max(0, (int) from.X); x < Math.Min(_drawn.GetLength(0), MathF.Ceiling(to.X)); x++)
                {
                    if (_drawn[x, y])
                        count++;
                }
            }

            return count;
        }
    }

    /// <summary>The largest zoom at which all of the canvas fits.</summary>
    private int Whole(Vector2 room)
    {
        return (int) MathF.Max(1, MathF.Floor(MathF.Min(room.X, room.Y) / _canvas.Size));
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        if (args.Delta.Y == 0)
            return;

        Zoom(args.Delta.Y > 0, args.GlobalPixelPosition.Position - GlobalPixelPosition);
        args.Handle();
    }

    /// <summary>Zooms in or out by a step, with what is at a point of the view, in screen pixels, staying there.</summary>
    public void Zoom(bool closer, Vector2 at)
    {
        var room = (Vector2) PixelSize;
        var whole = Whole(room);
        var cell = _cell == 0 ? whole : _cell;
        var next = closer
            ? Math.Min(cell + Math.Max(1, cell / 4), Math.Max(MaxCell, whole))
            : Math.Max(cell - Math.Max(1, cell / 5), whole);
        if (next == cell)
            return;

        _middle = (at - _canvas.PixelPosition) / cell + (room / 2 - at) / next;
        _cell = next;
        InvalidateArrange();
    }

    /// <summary>Moves the canvas along with the mouse, in screen pixels.</summary>
    public void Pan(Vector2 by)
    {
        if (_cell == 0)
            return;

        _middle -= by / _cell;
        InvalidateArrange();
    }
}
