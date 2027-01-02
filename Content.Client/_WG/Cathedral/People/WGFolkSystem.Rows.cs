using System.Numerics;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Buckle.Components;

namespace Content.Client._WG.Cathedral.People;

/// <summary>A row in the nave moves up for whoever sits down in the seat that is kept at its end.</summary>
public sealed partial class WGFolkSystem
{
    /// <summary>Tiles that each of them moves, seconds until the last one has, and how much later in that each is than the one before.</summary>
    private const float Along = 0.16f, MovesFor = 1.4f, After = 0.15f;

    /// <summary>The seats at the end of a row that somebody has sat down in.</summary>
    private readonly Dictionary<Vector2i, Row> _rows = new();
    private readonly HashSet<Vector2i> _taken = new();

    /// <summary>Finds who has sat down at the end of a row, and moves each of those rows a little further along, or back.</summary>
    private void MoveRows(EntityUid map, WGCathedralLayerComponent layer, float frameTime)
    {
        _taken.Clear();
        var visitors = EntityQueryEnumerator<WGNaveVisitorComponent, BuckleComponent>();
        while (visitors.MoveNext(out _, out _, out var buckle))
        {
            // Everyone else's seat is somebody's, and a wheelchair is nobody's row.
            if (buckle.BuckledTo is not { } seat || HasComp<WGFolkComponent>(seat) || !TryComp(seat, out TransformComponent? xform) || xform.MapUid != map || !xform.Anchored)
                continue;

            var tile = Tile(xform);
            _taken.Add(tile);
            if (!_rows.ContainsKey(tile))
                _rows[tile] = new Row { Way = tile.X + 0.5f < layer.Centre.X ? -1 : 1 };
        }

        foreach (var (tile, row) in _rows)
        {
            row.At = Math.Clamp(row.At + (_taken.Contains(tile) ? frameTime : -frameTime) / MovesFor, 0f, 1f);
            if (row.At <= 0f)
                _rows.Remove(tile);
        }
    }

    /// <summary>How far somebody in a seat has moved along, as the screen lies.</summary>
    private Vector2 Moved(TransformComponent xform)
    {
        if (_rows.Count == 0)
            return Vector2.Zero;

        var here = Tile(xform);
        foreach (var (tile, row) in _rows)
        {
            var from = (here.X - tile.X) * row.Way;
            if (tile.Y != here.Y || from is < 1 or > 5)
                continue;

            var share = Math.Clamp((row.At - (from - 1) * After) / (1f - 4 * After), 0f, 1f);
            return _eyes.CurrentEye.Rotation.RotateVec(new Vector2(row.Way * share * Along, 0f));
        }

        return Vector2.Zero;
    }

    /// <summary>Which way a row lies from the seat at its end, and how far it has moved, 0 to 1.</summary>
    private sealed class Row
    {
        public int Way;
        public float At;
    }
}
