using System.Numerics;
using System.Text;

namespace Content.Shared._WG.MappingTools;

/// <summary>
/// Quarter-turn transforms of a selection, shared so the client preview matches what the server does.
/// Turns are clockwise; a selection keeps its centre when turned.
/// </summary>
public static class MappingToolsMath
{
    /// <summary>The <see cref="OutlineKey"/> of a tile that fills its cell.</summary>
    public const string FullOutline = "0,0;0,100;100,0;100,100;";

    /// <summary>How far apart, in tiles, two corners of a body may be and still count as one.</summary>
    private const float BodyTolerance = 0.03f;

    /// <summary>How far, in tiles, a mirrored body may sit from where its tile puts it, as few are quite centred.</summary>
    private const float OffCentre = 0.25f;

    /// <summary>
    /// Normalises a turn count to 0-3.
    /// </summary>
    public static int Normalize(int turns)
    {
        return (turns % 4 + 4) % 4;
    }

    public static Vector2i RotatedSize(Vector2i size, int turns)
    {
        return Normalize(turns) % 2 == 0 ? size : new Vector2i(size.Y, size.X);
    }

    /// <summary>
    /// Rotates a cell relative to the bottom-left of a box of the given size.
    /// </summary>
    public static Vector2i RotateCell(Vector2i cell, Vector2i size, int turns)
    {
        for (var i = 0; i < Normalize(turns); i++)
        {
            cell = new Vector2i(cell.Y, size.X - 1 - cell.X);
            size = new Vector2i(size.Y, size.X);
        }

        return cell;
    }

    /// <summary>
    /// Rotates a position relative to the bottom-left of a box of the given size.
    /// </summary>
    public static Vector2 RotatePoint(Vector2 point, Vector2i size, int turns)
    {
        for (var i = 0; i < Normalize(turns); i++)
        {
            point = new Vector2(point.Y, size.X - point.X);
            size = new Vector2i(size.Y, size.X);
        }

        return point;
    }

    /// <summary>
    /// The rotation to add to an entity turned with its selection.
    /// </summary>
    public static Angle RotationDelta(int turns)
    {
        return Angle.FromDegrees(-90 * Normalize(turns));
    }

    /// <summary>
    /// Where the bottom-left of <paramref name="extent"/> lands after the move.
    /// </summary>
    public static Vector2i DestinationOrigin(Box2i extent, Vector2i offset, int turns)
    {
        var size = extent.Size;
        var rotated = RotatedSize(size, turns);
        var shift = new Vector2i(FloorDiv(size.X - rotated.X, 2), FloorDiv(size.Y - rotated.Y, 2));
        return extent.BottomLeft + shift + offset;
    }

    /// <summary>
    /// Maps a cell in <paramref name="extent"/> to where the move puts it.
    /// </summary>
    public static Vector2i TransformCell(Vector2i cell, Box2i extent, Vector2i offset, int turns)
    {
        return DestinationOrigin(extent, offset, turns) + RotateCell(cell - extent.BottomLeft, extent.Size, turns);
    }

    /// <summary>
    /// Maps a grid-local position in <paramref name="extent"/> to where the move puts it.
    /// </summary>
    public static Vector2 TransformPoint(Vector2 point, Box2i extent, Vector2i offset, int turns)
    {
        return DestinationOrigin(extent, offset, turns) + RotatePoint(point - extent.BottomLeft, extent.Size, turns);
    }

    /// <summary>
    /// Maps a box of cells inside <paramref name="extent"/> to where the move puts it.
    /// </summary>
    public static Box2i TransformBox(Box2i box, Box2i extent, Vector2i offset, int turns)
    {
        var a = TransformCell(box.BottomLeft, extent, offset, turns);
        var b = TransformCell(box.TopRight - Vector2i.One, extent, offset, turns);
        return new Box2i(Vector2i.ComponentMin(a, b), Vector2i.ComponentMax(a, b) + Vector2i.One);
    }

    /// <summary>
    /// The bottom-left cell for a paste of the given size centred on <paramref name="cursor"/>.
    /// </summary>
    public static Vector2i PasteOrigin(Vector2i cursor, Vector2i size, int turns)
    {
        var rotated = RotatedSize(size, turns);
        return cursor - new Vector2i(rotated.X / 2, rotated.Y / 2);
    }

    /// <summary>
    /// The cell a grid-local position falls in.
    /// </summary>
    public static Vector2i CellOf(Vector2 local)
    {
        return new Vector2i((int) MathF.Floor(local.X), (int) MathF.Floor(local.Y));
    }

    public static bool Contains(Box2i box, Vector2i cell)
    {
        return cell.X >= box.Left && cell.X < box.Right && cell.Y >= box.Bottom && cell.Y < box.Top;
    }

    /// <summary>
    /// The smallest box holding both corner cells.
    /// </summary>
    public static Box2i FromCorners(Vector2i a, Vector2i b)
    {
        return new Box2i(Vector2i.ComponentMin(a, b), Vector2i.ComponentMax(a, b) + Vector2i.One);
    }

    /// <summary>
    /// Grows <paramref name="box"/> to hold <paramref name="cell"/>; an empty box becomes that cell.
    /// </summary>
    public static Box2i Include(Box2i? box, Vector2i cell)
    {
        var single = new Box2i(cell, cell + Vector2i.One);
        if (box is not { } b)
            return single;

        return new Box2i(Vector2i.ComponentMin(b.BottomLeft, cell), Vector2i.ComponentMax(b.TopRight, cell + Vector2i.One));
    }

    /// <summary>
    /// Mirrors a cell of <paramref name="extent"/> across its vertical axis (left-right), or its horizontal one when
    /// <paramref name="vertical"/> is set (top-bottom).
    /// </summary>
    public static Vector2i MirrorCell(Vector2i cell, Box2i extent, bool vertical)
    {
        return vertical
            ? new Vector2i(cell.X, extent.Bottom + extent.Top - 1 - cell.Y)
            : new Vector2i(extent.Left + extent.Right - 1 - cell.X, cell.Y);
    }

    public static Vector2 MirrorPoint(Vector2 point, Box2i extent, bool vertical)
    {
        return vertical
            ? new Vector2(point.X, extent.Bottom + extent.Top - point.Y)
            : new Vector2(extent.Left + extent.Right - point.X, point.Y);
    }

    /// <summary>
    /// The facing a mirrored entity takes. Angles count counterclockwise from south, so a left-right mirror negates
    /// them and a top-bottom one reflects them about east-west.
    /// </summary>
    public static Angle MirrorAngle(Angle angle, bool vertical)
    {
        return (vertical ? new Angle(Math.PI - angle.Theta) : new Angle(-angle.Theta)).Reduced();
    }

    /// <summary>
    /// Whether a body facing <paramref name="turned"/> covers the mirror image of itself facing
    /// <paramref name="rotation"/>, and by how many whole tiles its origin has to move for that.
    /// <paramref name="points"/> are its corners from its origin; no points always match.
    /// </summary>
    public static bool TryMirrorBody(IReadOnlyList<Vector2> points, Angle rotation, Angle turned, bool vertical,
        out Vector2 shift)
    {
        shift = Vector2.Zero;
        if (points.Count == 0)
            return true;

        var wanted = new List<Vector2>(points.Count);
        var got = new List<Vector2>(points.Count);
        foreach (var point in points)
        {
            var standing = rotation.RotateVec(point);
            wanted.Add(vertical ? new Vector2(standing.X, -standing.Y) : new Vector2(-standing.X, standing.Y));
            got.Add(turned.RotateVec(point));
        }

        var offset = Middle(wanted) - Middle(got);
        var whole = new Vector2(MathF.Round(offset.X), MathF.Round(offset.Y));
        if ((offset - whole).Length() > OffCentre || whole != Vector2.Zero && !LeavesTile(points))
            return false;

        foreach (var point in got)
        {
            var at = wanted.FindIndex(other => (other - point - offset).Length() < BodyTolerance);
            if (at < 0)
                return false;

            wanted.RemoveAt(at);
        }

        shift = whole;
        return true;
    }

    /// <summary>Whether a body reaches past the tile its origin is in; one that doesn't stays in that tile.</summary>
    private static bool LeavesTile(IReadOnlyList<Vector2> points)
    {
        foreach (var point in points)
        {
            if (MathF.Abs(point.X) > 0.6f || MathF.Abs(point.Y) > 0.6f)
                return true;
        }

        return false;
    }

    private static Vector2 Middle(List<Vector2> points)
    {
        var sum = Vector2.Zero;
        foreach (var point in points)
        {
            sum += point;
        }

        return sum / points.Count;
    }

    /// <summary>A tile's outline as text, the same whichever corner its definition starts at.</summary>
    public static string OutlineKey(IEnumerable<Vector2> corners)
    {
        var keys = new List<(int X, int Y)>();
        foreach (var corner in corners)
        {
            keys.Add(((int) MathF.Round(corner.X * 100f), (int) MathF.Round(corner.Y * 100f)));
        }

        keys.Sort();
        var text = new StringBuilder();
        foreach (var (x, y) in keys)
        {
            text.Append(x).Append(',').Append(y).Append(';');
        }

        return text.ToString();
    }

    /// <summary>How many letters two ids start with in common.</summary>
    public static int SharedPrefix(string a, string b)
    {
        var length = 0;
        while (length < a.Length && length < b.Length && a[length] == b[length])
        {
            length++;
        }

        return length;
    }

    /// <summary>
    /// The tile rotation-mirroring state that looks like <paramref name="state"/> turned clockwise.
    /// </summary>
    public static byte RotateTileState(byte state, int turns)
    {
        for (var i = 0; i < Normalize(turns); i++)
        {
            // A clockwise turn puts what was at bottom-right in the bottom-left, and so on round.
            state = FindTileState(state, [1, 2, 3, 0]);
        }

        return state;
    }

    /// <summary>
    /// The tile rotation-mirroring state that looks like <paramref name="state"/> mirrored.
    /// </summary>
    public static byte MirrorTileState(byte state, bool vertical)
    {
        return FindTileState(state, vertical ? [3, 2, 1, 0] : [1, 0, 3, 2]);
    }

    /// <summary>
    /// Finds the state whose texture corners, at the tile's bottom-left, bottom-right, top-right and top-left, are
    /// the given state's corners taken from the positions in <paramref name="from"/>.
    /// </summary>
    private static byte FindTileState(byte state, int[] from)
    {
        var original = TileCorners(state);
        for (byte candidate = 0; candidate < 8; candidate++)
        {
            var corners = TileCorners(candidate);
            var match = true;
            for (var i = 0; i < 4 && match; i++)
            {
                match = corners[i] == original[from[i]];
            }

            if (match)
                return candidate;
        }

        return state;
    }

    /// <summary>
    /// Which texture corner each tile corner shows, as Clyde's grid renderer lays them out for a rotation-mirroring
    /// byte: rotations are the low two bits and 4 adds a mirror.
    /// </summary>
    private static (int X, int Y)[] TileCorners(int state)
    {
        (int X, int Y) lb = (0, 0), rb = (1, 0), rt = (1, 1), lt = (0, 1);
        if (state != 0)
        {
            for (var r = 0; r < state % 4; r++)
            {
                (lb, rb, rt, lt) = (lt, lb, rb, rt);
            }

            if (state >= 4)
            {
                if (state % 2 == 0)
                {
                    lb.X = 1 - lb.X;
                    rb.X = 1 - rb.X;
                    rt.X = 1 - rt.X;
                    lt.X = 1 - lt.X;
                }
                else
                {
                    lb.Y = 1 - lb.Y;
                    rb.Y = 1 - rb.Y;
                    rt.Y = 1 - rt.Y;
                    lt.Y = 1 - lt.Y;
                }
            }
        }

        return [lb, rb, rt, lt];
    }

    private static int FloorDiv(int a, int b)
    {
        return (int) MathF.Floor(a / (float) b);
    }
}
