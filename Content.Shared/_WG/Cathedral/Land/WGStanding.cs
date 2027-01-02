using System.Linq;
using System.Numerics;
using Content.Shared._WG.Cathedral.Sight;

namespace Content.Shared._WG.Cathedral.Land;

/// <summary>The people waiting round the church, one place for each name on the Wall. Pure, the same on both sides.</summary>
public static class WGStanding
{
    /// <summary>Places that are taken before there is a name on the Wall.</summary>
    public const int First = 300;

    /// <summary>Tiles from the middle of the church to the last of them.</summary>
    public const int Reach = 70;

    /// <summary>One tile in this many is a place, until all of those are gone.</summary>
    private const float Apart = 0.25f;

    /// <summary>The church itself, the place before its porch that they are counted from, and the great doors at the back of the porch, from its middle.</summary>
    private static readonly Box2i Church = new(-31, -49, 31, 49);
    public static readonly Vector2 Porch = new(0.5f, -51.5f), Doors = new(0.5f, -33.5f);

    private static List<Vector2i>? _order;
    private static Dictionary<Vector2i, int>? _places;

    /// <summary>How many places there are.</summary>
    public static int Most => Places.Count;

    private static List<Vector2i> Order => _order ??= Lay();
    private static Dictionary<Vector2i, int> Places => _places ??= Order.Select((tile, place) => (tile, place)).ToDictionary(one => one.tile, one => one.place);

    /// <summary>Which place a tile is, from the middle of the church, counted from the porch; null if nobody can stand there.</summary>
    public static int? At(Vector2i tile) => Places.TryGetValue(tile, out var place) ? place : null;

    /// <summary>The tile of a place, from the middle of the church.</summary>
    public static Vector2i Tile(int place) => Order[place];

    /// <summary>Whether somebody stands on a tile, counted from the middle of the church.</summary>
    public static bool Taken(Vector2i tile, int count) => At(tile) is { } place && place < count;

    private static List<Vector2i> Lay()
    {
        var tiles = new List<Vector2i>();
        for (var x = -Reach; x <= Reach; x++)
        for (var y = -Reach; y <= Reach; y++)
        {
            var tile = new Vector2i(x, y);
            if (tile.Length <= Reach && !Church.Contains(tile))
                tiles.Add(tile);
        }

        return tiles.OrderBy(tile => WGCathedralSight.Share(tile.X + 91, tile.Y) < Apart ? 0 : 1)
            .ThenBy(tile => (new Vector2(tile.X + 0.5f, tile.Y + 0.5f) - Porch).LengthSquared()).ThenBy(tile => tile.X).ToList();
    }
}
