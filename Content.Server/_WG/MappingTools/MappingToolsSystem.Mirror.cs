using System.Linq;
using System.Numerics;
using Content.Server.NodeContainer.Nodes;
using Content.Shared._Mono.GridEdgeMarker;
using Content.Shared._WG.MappingTools;
using Content.Shared.Atmos;
using Content.Shared.Maps;
using Content.Shared.NodeContainer;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.MappingTools;

/// <summary>Where mirrored entities go and face, and which floor tile is the mirrored or turned one of another.</summary>
public sealed partial class MappingToolsSystem
{
    /// <summary>Most names the notice about things without a mirror image lists.</summary>
    private const int MaxMirrorNames = 3;

    /// <summary>Letters two tile ids must start with to be of one family, such as LatticeCornerNE and LatticeCornerNW.</summary>
    private const int TileFamilyPrefix = 5;

    /// <summary>The tiles that don't fill their cell, by outline; made on first use.</summary>
    private Dictionary<string, List<ContentTileDefinition>>? _shapedTiles;

    /// <summary>
    /// Where each selected entity goes when mirrored. One whose body or pipes no quarter turn can mirror takes the
    /// plain mirrored facing and is listed in <paramref name="unmatched"/>.
    /// </summary>
    private Dictionary<EntityUid, MappingPose> MirrorPoses(Resolved sel, bool vertical, out List<EntityUid> unmatched)
    {
        unmatched = new List<EntityUid>();
        var poses = new Dictionary<EntityUid, MappingPose>(sel.Entities.Count);
        foreach (var uid in sel.Entities)
        {
            var old = PoseOf(uid);
            if (!TryMirrorFacing(uid, old, vertical, out var rotation, out var shift))
                unmatched.Add(uid);

            poses[uid] = old with
            {
                Position = MappingToolsMath.MirrorPoint(old.Position, sel.Extent, vertical) + shift,
                Rotation = rotation,
            };
        }

        return poses;
    }

    /// <summary>
    /// The facing a mirrored entity takes, and by how many tiles an anchored one's origin moves for its body to cover
    /// the mirrored cells. A diagonal wall needs a quarter turn and a wide machine a shift, as neither is the same on
    /// both sides. Lopsided pipe fittings (bends, T-junctions, mixers) take whichever turn gives them the mirrored
    /// connections.
    /// </summary>
    private bool TryMirrorFacing(EntityUid uid, MappingPose pose, bool vertical, out Angle rotation, out Vector2 shift)
    {
        var plain = MappingToolsMath.MirrorAngle(pose.Rotation, vertical);
        rotation = plain;
        shift = Vector2.Zero;

        // The plain mirror goes first, so whatever is symmetric keeps the expected facing.
        var turns = new List<Angle> { plain, plain + Math.PI / 2, plain + Math.PI, plain - Math.PI / 2 };
        if (TryComp(uid, out NodeContainerComponent? nodes))
        {
            var pipes = nodes.Nodes.Values.OfType<PipeNode>().ToList();
            turns.RemoveAll(turn => pipes.Any(pipe => pipe.OriginalPipeDirection.RotatePipeDirection(turn) !=
                MirrorPipeDirection(pipe.OriginalPipeDirection.RotatePipeDirection(pose.Rotation), vertical)));
        }

        if (turns.Count == 0)
            return false;

        rotation = turns[0].Reduced();
        if (!pose.Anchored)
            return true;

        var body = BodyPoints(uid);
        foreach (var turn in turns)
        {
            if (!MappingToolsMath.TryMirrorBody(body, pose.Rotation, turn, vertical, out var offset))
                continue;

            rotation = turn.Reduced();
            shift = offset;
            return true;
        }

        return false;
    }

    /// <summary>
    /// The corner points of an entity's hard fixtures, or the ends of the line a radar edge marker draws, from its
    /// origin and before its rotation.
    /// </summary>
    private List<Vector2> BodyPoints(EntityUid uid)
    {
        var points = new List<Vector2>();
        if (TryComp(uid, out GridEdgeMarkerComponent? edge))
        {
            points.Add(edge.Begin);
            points.Add(edge.End);
            return points;
        }

        if (!TryComp(uid, out FixturesComponent? fixtures))
            return points;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (!fixture.Hard)
                continue;

            switch (fixture.Shape)
            {
                case PolygonShape polygon:
                    points.AddRange(polygon.Vertices);
                    break;
                case PhysShapeAabb aabb:
                    points.Add(aabb.LocalBounds.BottomLeft);
                    points.Add(aabb.LocalBounds.BottomRight);
                    points.Add(aabb.LocalBounds.TopRight);
                    points.Add(aabb.LocalBounds.TopLeft);
                    break;
                case PhysShapeCircle circle:
                    points.Add(circle.Position + new Vector2(circle.Radius, 0f));
                    points.Add(circle.Position - new Vector2(circle.Radius, 0f));
                    points.Add(circle.Position + new Vector2(0f, circle.Radius));
                    points.Add(circle.Position - new Vector2(0f, circle.Radius));
                    break;
            }
        }

        return points;
    }

    /// <summary>Names the mirrored things that have no mirror image, so the mapper can check them.</summary>
    private void TellUnmatched(ICommonSession session, List<EntityUid> unmatched)
    {
        if (unmatched.Count == 0)
            return;

        var names = unmatched.Select(uid => Name(uid)).Distinct().ToList();
        var listed = string.Join(", ", names.Take(MaxMirrorNames));
        _popup.PopupCursor(Loc.GetString("wg-mapping-tools-mirror-unmatched", ("names", listed),
            ("more", Math.Max(0, names.Count - MaxMirrorNames))), session);
    }

    private static PipeDirection MirrorPipeDirection(PipeDirection direction, bool vertical)
    {
        var (a, b) = vertical ? (PipeDirection.North, PipeDirection.South) : (PipeDirection.East, PipeDirection.West);
        var result = direction & ~(a | b);
        if (direction.HasFlag(a))
            result |= b;
        if (direction.HasFlag(b))
            result |= a;

        return result;
    }

    /// <summary>
    /// Turns a tile with its selection: a rotatable one in place, and one that doesn't fill its cell, such as a
    /// lattice corner, by taking the tile of its family that has the turned outline.
    /// </summary>
    private Tile RotateTile(Tile tile, int turns)
    {
        if (turns == 0 || tile.IsEmpty)
            return tile;

        tile = ShapedTile(tile, point => MappingToolsMath.RotatePoint(point, Vector2i.One, turns));
        return _tileDefs[tile.TypeId].AllowRotationMirror
            ? new Tile(tile.TypeId, tile.Flags, tile.Variant, MappingToolsMath.RotateTileState(tile.RotationMirroring, turns))
            : tile;
    }

    /// <summary>Mirrors a tile with its selection, as <see cref="RotateTile"/> turns one.</summary>
    private Tile MirrorTile(Tile tile, bool vertical)
    {
        if (tile.IsEmpty)
            return tile;

        tile = ShapedTile(tile, point => MappingToolsMath.MirrorPoint(point, new Box2i(0, 0, 1, 1), vertical));
        return _tileDefs[tile.TypeId].AllowRotationMirror
            ? new Tile(tile.TypeId, tile.Flags, tile.Variant, MappingToolsMath.MirrorTileState(tile.RotationMirroring, vertical))
            : tile;
    }

    /// <summary>
    /// The tile of the same family whose outline is this one's with every corner mapped; the tile itself when it fills
    /// its cell, looks the same mapped, or has no such relative.
    /// </summary>
    private Tile ShapedTile(Tile tile, Func<Vector2, Vector2> map)
    {
        var definition = (ContentTileDefinition) _tileDefs[tile.TypeId];
        var outline = MappingToolsMath.OutlineKey(definition.Vertices);
        if (outline == MappingToolsMath.FullOutline)
            return tile;

        var mapped = MappingToolsMath.OutlineKey(definition.Vertices.Select(map));
        if (mapped == outline || !ShapedTiles().TryGetValue(mapped, out var candidates))
            return tile;

        ContentTileDefinition? best = null;
        var longest = TileFamilyPrefix - 1;
        foreach (var candidate in candidates)
        {
            var shared = MappingToolsMath.SharedPrefix(definition.ID, candidate.ID);
            if (shared <= longest)
                continue;

            best = candidate;
            longest = shared;
        }

        return best == null
            ? tile
            : new Tile(best.TileId, tile.Flags, tile.Variant < best.Variants ? tile.Variant : (byte) 0, tile.RotationMirroring);
    }

    private Dictionary<string, List<ContentTileDefinition>> ShapedTiles()
    {
        if (_shapedTiles != null)
            return _shapedTiles;

        _shapedTiles = new Dictionary<string, List<ContentTileDefinition>>();
        foreach (var definition in _tileDefs)
        {
            if (definition is not ContentTileDefinition content)
                continue;

            var outline = MappingToolsMath.OutlineKey(content.Vertices);
            if (outline != MappingToolsMath.FullOutline)
                _shapedTiles.GetOrNew(outline).Add(content);
        }

        return _shapedTiles;
    }
}
