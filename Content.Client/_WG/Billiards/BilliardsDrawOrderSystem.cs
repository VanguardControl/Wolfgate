using System.Numerics;
using Content.Shared._WG.Billiards;
using Robust.Client.ComponentTrees;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.Billiards;

/// <summary>
/// Draws people behind or beside a billiards table under it, as its art reaches past its footprint. They keep their
/// own draw depth outside the drawing of a frame, so nothing else that reads or saves it sees the change.
/// </summary>
public sealed partial class BilliardsDrawOrderSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SpriteTreeSystem _spriteTree = default!;

    /// <summary>How far from a table's footprint its art and a person's can still overlap, in tiles.</summary>
    private const float Reach = 0.9f;

    /// <summary>
    /// How far past a table's footprint someone still counts as standing on it. It covers the gaps between the pieces of
    /// one table, and is less than the space a person beside the table takes up.
    /// </summary>
    private const float OnTable = 0.2f;

    /// <summary>The furthest a table's centre can be off screen with its edge still in view.</summary>
    private const float ViewMargin = 3f;

    private readonly List<Box2> _tables = new();
    private readonly List<Entity<SpriteComponent, TransformComponent>> _nearby = new();
    private readonly List<(Entity<SpriteComponent?> Sprite, int Depth)> _lowered = new();

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new BilliardsDrawOrderOverlay(this));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<BilliardsDrawOrderOverlay>();
        Restore();
    }

    /// <summary>
    /// Moves everyone behind or beside a table in view to the tables' depth, where whoever stands further up the screen
    /// is drawn first.
    /// </summary>
    public void Lower(MapId mapId, Box2 view, Angle eyeRotation)
    {
        Restore();
        _tables.Clear();
        _nearby.Clear();

        var seen = view.Enlarged(ViewMargin);
        var query = EntityQueryEnumerator<WGBilliardsTableComponent, FixturesComponent, TransformComponent>();
        while (query.MoveNext(out _, out var fixtures, out var xform))
        {
            if (xform.MapID != mapId)
                continue;

            var (position, rotation) = _transform.GetWorldPositionRotation(xform);
            if (!seen.Contains(position)
                || !TryGetFootprint(fixtures,
                    new Transform(eyeRotation.RotateVec(position), rotation + eyeRotation),
                    out var footprint))
            {
                continue;
            }

            _tables.Add(footprint);
            var around = Box2.CenteredAround((-eyeRotation).RotateVec(footprint.Center),
                new Vector2(MathF.Max(footprint.Width, footprint.Height) + Reach * 2f));
            _spriteTree.QueryAabb(_nearby, mapId, around);
        }

        foreach (var (uid, sprite, xform) in _nearby)
        {
            // Someone near two tables is listed twice, but is off this depth the second time.
            if (sprite.DrawDepth != (int) DrawDepth.Mobs
                || !IsBehind(eyeRotation.RotateVec(_transform.GetWorldPosition(xform)), _tables))
            {
                continue;
            }

            _lowered.Add(((uid, sprite), sprite.DrawDepth));
            _sprite.SetDrawDepth((uid, sprite), (int) DrawDepth.Objects);
        }
    }

    /// <summary>Gives everyone <see cref="Lower"/> moved their own depth back.</summary>
    public void Restore()
    {
        foreach (var (sprite, depth) in _lowered)
        {
            _sprite.SetDrawDepth(sprite, depth);
        }

        _lowered.Clear();
    }

    /// <summary>
    /// Whether someone is close behind or beside one of the tables, rather than in front of them or on one. Positions
    /// are turned with the eye, so up is up on screen.
    /// </summary>
    private static bool IsBehind(Vector2 person, List<Box2> tables)
    {
        var behind = false;
        foreach (var table in tables)
        {
            if (table.Enlarged(OnTable).Contains(person))
                return false;

            behind |= person.Y >= table.Bottom && table.Enlarged(Reach).Contains(person);
        }

        return behind;
    }

    private static bool TryGetFootprint(FixturesComponent fixtures, Transform transform, out Box2 footprint)
    {
        footprint = default;
        var found = false;
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (!fixture.Hard)
                continue;

            for (var child = 0; child < fixture.Shape.ChildCount; child++)
            {
                var bounds = fixture.Shape.ComputeAABB(transform, child);
                footprint = found ? footprint.Union(bounds) : bounds;
                found = true;
            }
        }

        return found;
    }
}

/// <summary>Draws nothing: runs <see cref="BilliardsDrawOrderSystem"/> just before sprites are sorted and once they are drawn.</summary>
public sealed class BilliardsDrawOrderOverlay : Overlay
{
    private readonly BilliardsDrawOrderSystem _order;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities | OverlaySpace.WorldSpaceBelowFOV;

    public BilliardsDrawOrderOverlay(BilliardsDrawOrderSystem order)
    {
        _order = order;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Space == OverlaySpace.WorldSpaceBelowEntities)
            _order.Lower(args.MapId, args.WorldAABB, args.Viewport.Eye?.Rotation ?? Angle.Zero);
        else
            _order.Restore();
    }
}
