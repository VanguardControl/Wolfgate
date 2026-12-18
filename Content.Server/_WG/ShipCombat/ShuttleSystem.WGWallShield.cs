using System.Numerics;
using Content.Shared._WG.CCVar;

namespace Content.Server.Shuttles.Systems;

/// <summary>
/// Walls in a ship collision: what lies behind one still standing takes only a share of the energy. The impact works
/// outward from the contact in square rings, and each tile takes its cover from the one tile before it on the way out,
/// so an impact costs one step a tile however wide it is.
/// </summary>
public sealed partial class ShuttleSystem
{
    /// <summary>Tiles less than this far behind the contact are the hull's own face, which nothing stands in front of.</summary>
    private const float WgFaceDepth = 0.5f;

    private float _wgWallShare;

    /// <summary>Whether each tile about the contact is covered, or holds a standing wall. Reused between impacts.</summary>
    private bool[] _wgCovered = Array.Empty<bool>();

    private Comparison<ImpactTileData>? _wgOutward;
    private bool _wgShielding;
    private Vector2i _wgContact;
    private Vector2 _wgInward;
    private int _wgReach;
    private int _wgRing;

    private void InitializeWallShield()
    {
        Subs.CVar(_cfg, ShipCombatCVars.ImpactWallShare, value => _wgWallShare = float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 1f, true);
    }

    /// <summary>Sorts an impact's tiles outward from the contact and clears the cover map for it.</summary>
    private void WgShieldImpact(EntityUid grid, List<ImpactTileData> tiles, Vector2i contact, Vector2 push)
    {
        _wgShielding = _wgWallShare < 1f && tiles.Count > 1;
        if (!_wgShielding)
            return;

        _wgContact = contact;
        _wgRing = 0;
        _wgReach = 0;
        foreach (var tile in tiles)
            _wgReach = Math.Max(_wgReach, WgRing(tile.Tile - contact));

        var span = 2 * _wgReach + 1;
        if (_wgCovered.Length < span * span)
            _wgCovered = new bool[span * span];
        else
            Array.Clear(_wgCovered, 0, span * span);

        // The hull is pushed away from what it hit, so the push points inward. A hull that isn't moved has none.
        _wgInward = float.IsFinite(push.X) && float.IsFinite(push.Y)
            ? (-_transform.GetWorldRotation(grid)).RotateVec(push)
            : Vector2.Zero;

        tiles.Sort(_wgOutward ??= (a, b) => WgRing(a.Tile - _wgContact).CompareTo(WgRing(b.Tile - _wgContact)));
    }

    /// <summary>The share of the energy that reaches a tile. Tiles must be asked for ring by ring, nearest first.</summary>
    private float WgWallShare(Vector2i tile)
    {
        if (!_wgShielding)
            return 1f;

        var offset = tile - _wgContact;
        var ring = WgRing(offset);
        while (_wgRing < ring)
            WgSpreadCover(++_wgRing);

        return _wgCovered[WgCell(offset.X, offset.Y)] ? _wgWallShare : 1f;
    }

    /// <summary>Notes that a wall on a tile outlasted the impact, so it covers what is behind it.</summary>
    private void WgStandingWall(Vector2i tile)
    {
        if (!_wgShielding)
            return;

        var offset = tile - _wgContact;
        _wgCovered[WgCell(offset.X, offset.Y)] = true;
    }

    /// <summary>Hands cover on to a whole ring, tiles and gaps alike, from the ring inside it.</summary>
    private void WgSpreadCover(int ring)
    {
        for (var x = -ring; x <= ring; x++)
        {
            WgTakeCover(x, ring, ring);
            WgTakeCover(x, -ring, ring);
        }

        for (var y = 1 - ring; y < ring; y++)
        {
            WgTakeCover(ring, y, ring);
            WgTakeCover(-ring, y, ring);
        }
    }

    private void WgTakeCover(int x, int y, int ring)
    {
        if (_wgInward != Vector2.Zero && x * _wgInward.X + y * _wgInward.Y < WgFaceDepth)
            return;

        var beforeX = x - (int) MathF.Round(x / (float) ring);
        var beforeY = y - (int) MathF.Round(y / (float) ring);
        _wgCovered[WgCell(x, y)] = _wgCovered[WgCell(beforeX, beforeY)];
    }

    private int WgCell(int x, int y)
    {
        return x + _wgReach + (y + _wgReach) * (2 * _wgReach + 1);
    }

    private static int WgRing(Vector2i offset)
    {
        return Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y));
    }
}
