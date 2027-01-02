using System.Numerics;

namespace Content.Server._WG.NpcNav;

/// <summary>How much room a ship leaves on a tile of the ground she stands on.</summary>
public enum WGHullRoom : byte
{
    Open,

    /// <summary>Beside her, too close for someone to walk there.</summary>
    Tight,

    Under,
}

/// <summary>Which tiles of a planet's ground a ship stands on or comes too close to. It never changes once made.</summary>
public sealed class WGHullOutline
{
    /// <summary>How near her deck the middle of a tile may be for someone to walk there, in tiles.</summary>
    private const float Space = 0.45f;

    /// <summary>The ground's tiles round her; the outermost are always open.</summary>
    public readonly Box2i Box;

    public readonly Matrix3x2 ToShip;

    private readonly Box2i _deck;
    private readonly bool[] _tiles;
    private readonly WGHullRoom[] _room;

    /// <param name="deck">The ship's own tiles.</param>
    /// <param name="toGround">From her frame to the ground's.</param>
    /// <param name="toShip">From the ground's frame to hers.</param>
    public WGHullOutline(List<Vector2i> deck, Matrix3x2 toGround, Matrix3x2 toShip)
    {
        ToShip = toShip;
        if (deck.Count == 0)
        {
            _tiles = Array.Empty<bool>();
            _room = Array.Empty<WGHullRoom>();
            return;
        }

        _deck = new Box2i(deck[0], deck[0] + Vector2i.One);
        foreach (var tile in deck)
        {
            _deck = _deck.UnionTile(tile);
        }

        _tiles = new bool[_deck.Area];
        foreach (var tile in deck)
        {
            _tiles[Index(_deck, tile)] = true;
        }

        var bounds = toGround.TransformBox(new Box2(_deck.BottomLeft, _deck.TopRight));
        Box = new Box2i((int) MathF.Floor(bounds.Left) - 1, (int) MathF.Floor(bounds.Bottom) - 1,
            (int) MathF.Ceiling(bounds.Right) + 1, (int) MathF.Ceiling(bounds.Top) + 1);
        _room = new WGHullRoom[Box.Area];
        for (var x = Box.Left; x < Box.Right; x++)
        for (var y = Box.Bottom; y < Box.Top; y++)
        {
            _room[Index(Box, new Vector2i(x, y))] = Judge(new Vector2(x + 0.5f, y + 0.5f));
        }
    }

    /// <summary>How much room she leaves on a tile of the ground.</summary>
    public WGHullRoom Room(Vector2i tile)
    {
        return Box.ContainsTile(tile) ? _room[Index(Box, tile)] : WGHullRoom.Open;
    }

    /// <summary>Whether a point of the ground lies under her deck.</summary>
    public bool IsUnder(Vector2 ground)
    {
        return IsDeck(Vector2.Transform(ground, ToShip).Floored());
    }

    private WGHullRoom Judge(Vector2 ground)
    {
        var at = Vector2.Transform(ground, ToShip);
        if (IsDeck(at.Floored()))
            return WGHullRoom.Under;

        var from = (at - new Vector2(Space)).Floored();
        var to = (at + new Vector2(Space)).Floored();
        for (var x = from.X; x <= to.X; x++)
        for (var y = from.Y; y <= to.Y; y++)
        {
            var near = Vector2.Clamp(at, new Vector2(x, y), new Vector2(x + 1, y + 1));
            if (IsDeck(new Vector2i(x, y)) && Vector2.DistanceSquared(at, near) <= Space * Space)
                return WGHullRoom.Tight;
        }

        return WGHullRoom.Open;
    }

    private bool IsDeck(Vector2i tile)
    {
        return _deck.ContainsTile(tile) && _tiles[Index(_deck, tile)];
    }

    private static int Index(Box2i box, Vector2i tile)
    {
        return (tile.X - box.Left) * box.Height + tile.Y - box.Bottom;
    }
}
