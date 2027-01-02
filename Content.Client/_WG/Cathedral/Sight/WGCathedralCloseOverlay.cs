using System.Numerics;
using Content.Client._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared.Maps;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Cathedral.Sight;

/// <summary>The close round the church: worn footprints to open eyes, people standing in them as it is sung.</summary>
public sealed partial class WGCathedralCloseOverlay : Overlay
{
    /// <summary>Tiles from you within which they make room, and how close to you they stay.</summary>
    private const float Room = 1.3f;

    /// <summary>How far the middle of somebody is above where their feet are, the top of their head, and half of how wide they are.</summary>
    private const float Feet = 0.35f, Head = 0.95f, Wide = 0.35f;

    private static readonly ProtoId<ContentTileDefinition> Plate = "WGFloorCathedralClose";
    private static readonly ProtoId<WGFolkSetPrototype> Folk = "WGFolkShard";
    private static readonly Color Worn = Color.FromHex("#010101"), Rim = Color.FromHex("#5d556c");

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;

    /// <summary>The corners a foot is drawn with, and the most of its triangles' points that go to the card at once.</summary>
    private const int Sides = 12, Most = 4096;

    private readonly List<(Vector2 At, Entity<SpriteComponent> Who, Direction Faces, float Alpha, Vector2i Tile)> _people = new();
    private MapId _on;
    private Angle _turn;

    /// <summary>The hollows' triangles, drawn together: there may be eighty pairs in sight.</summary>
    private readonly DrawVertexUV2DColor[] _feet = new DrawVertexUV2DColor[Most];
    private int _points;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    /// <summary>The ground they were last drawn on, and whether anybody was.</summary>
    public EntityUid Map { get; private set; }
    public bool Anybody => _people.Count > 0;

    public WGCathedralCloseOverlay()
    {
        IoCManager.InjectDependencies(this);
        // Over the ground as it is sung.
        ZIndex = 3;
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        _people.Clear();
        return _entities.TryGetComponent<WGCathedralLayerComponent>(args.MapUid, out var layer) && layer is { Ground: true, Standing: > 0 }
               && (args.WorldAABB.ClosestPoint(layer.Centre) - layer.Centre).Length() <= WGStanding.Reach + 1;
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_entities.TryGetComponent<WGCathedralLayerComponent>(args.MapUid, out var layer)
            || !_entities.TryGetComponent<MapGridComponent>(args.MapUid, out var grid))
            return;

        var plate = _tiles[Plate].TileId;
        var amount = _entities.System<WGCathedralSightSystem>().Amount;
        var turn = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        var you = args.Viewport.Eye?.Position.Position ?? Vector2.Zero;
        var middle = layer.Centre.Floored();
        var folk = _entities.System<WGFolkSystem>();
        var handle = args.WorldHandle;
        var own = _entities.TryGetComponent<WGShutEyesComponent>(_player.LocalEntity, out var eyes) ? eyes.Hollows : null;
        (Map, _on, _turn) = (args.MapUid, args.MapId, turn);
        foreach (var tile in _entities.System<SharedMapSystem>().GetTilesIntersecting(args.MapUid, grid, args.WorldAABB.Enlarged(1f)))
        {
            var spot = tile.GridIndices - middle;
            if (tile.Tile.TypeId != plate || WGStanding.At(spot) is not { } place || place >= layer.Standing)
                continue;

            var off = new Vector2(WGCathedralSight.Share(tile.X, tile.Y + 17) - 0.5f, WGCathedralSight.Share(tile.X + 17, tile.Y) - 0.5f) * 0.45f;
            var at = new Vector2(tile.X + 0.5f, tile.Y + 0.5f) + off;
            var toChurch = layer.Centre - at;
            var yours = own == spot;
            Hollow(handle, at, toChurch.ToWorldAngle(), 1f - 0.75f * place / layer.Standing, yours ? amount : 0f);

            var sung = WGCathedralSungOverlay.Turned(tile.GridIndices, layer, amount);
            if (sung <= 0f || layer.Empty.BinarySearch(place) >= 0 || folk.Standing(Folk, tile.GridIndices) is not { } who)
                continue;

            // Half a step aside for whoever comes through.
            var from = at - you;
            var near = from.Length();
            if (near < Room)
                at += (near < 0.01f ? Vector2.UnitX : from / near) * (Room - near) * 0.6f;

            // Once the bell has been rung for you they have all turned round, but for one.
            var faces = ((layer.Alarm && !yours ? at - you : -toChurch).ToWorldAngle() + Angle.FromDegrees(180) + turn).GetCardinalDir();
            _people.Add((at, who, faces, sung, spot));
        }

        Flush(handle);
        if (_people.Count > 0)
            Stand(handle, turn);
    }

    /// <summary>Whoever is drawn at a place on the map: their tile from the middle of the church, and the top of their head. Of two it is the one in front.</summary>
    public (Vector2i Tile, Vector2 Head)? Under(MapCoordinates at)
    {
        for (var i = _people.Count - 1; i >= 0 && at.MapId == _on; i--)
        {
            var one = _people[i];
            var off = _turn.RotateVec(at.Position - one.At);
            if (MathF.Abs(off.X) <= Wide && off.Y is >= Feet - 0.5f and <= Head)
                return (one.Tile, one.At + (-_turn).RotateVec(Vector2.UnitY) * Head);
        }

        return null;
    }

    /// <summary>Two bare feet, heels together. The longer somebody has stood there the deeper they are. Your own are white, as far as you see it.</summary>
    private void Hollow(DrawingHandleWorld handle, Vector2 at, Angle way, float deep, float white)
    {
        var worn = Color.InterpolateBetween(Worn.WithAlpha(0.25f + 0.5f * deep), Color.White, white);
        for (var side = -1; side <= 1; side += 2)
        {
            var foot = Matrix3x2.CreateScale(0.055f, 0.13f)
                       * Matrix3Helpers.CreateRotation(Angle.FromDegrees(180 - side * 11))
                       * Matrix3x2.CreateTranslation(side * 0.085f, 0f)
                       * Matrix3Helpers.CreateRotation(way)
                       * Matrix3x2.CreateTranslation(at);
            Oval(handle, foot * Matrix3x2.CreateTranslation(0f, -0.03f), Rim.WithAlpha(0.28f * deep));
            Oval(handle, foot, worn);
        }
    }

    private void Oval(DrawingHandleWorld handle, Matrix3x2 shape, Color color)
    {
        if (_points + (Sides - 2) * 3 > Most)
            Flush(handle);

        var first = Corner(0);
        var last = Corner(1);
        for (var i = 2; i < Sides; i++)
        {
            var next = Corner(i);
            _feet[_points++] = first;
            _feet[_points++] = last;
            _feet[_points++] = next;
            last = next;
        }

        DrawVertexUV2DColor Corner(int n)
        {
            var (y, x) = MathF.SinCos(MathF.Tau * n / Sides);
            return new DrawVertexUV2DColor(Vector2.Transform(new Vector2(x, y), shape), color);
        }
    }

    private void Flush(DrawingHandleWorld handle)
    {
        if (_points == 0)
            return;

        handle.SetTransform(Matrix3x2.Identity);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, new ReadOnlySpan<DrawVertexUV2DColor>(_feet, 0, _points));
        _points = 0;
    }

    private void Stand(DrawingHandleWorld handle, Angle turn)
    {
        // What is nearer the bottom of the screen stands in front.
        var up = (-turn).RotateVec(Vector2.UnitY);
        _people.Sort((a, b) => Vector2.Dot(b.At, up).CompareTo(Vector2.Dot(a.At, up)));
        var sprites = _entities.System<SpriteSystem>();
        foreach (var (at, who, faces, alpha, _) in _people)
        {
            sprites.SetColor(who.AsNullable(), Color.White.WithAlpha(alpha));
            sprites.RenderSprite(who, handle, turn, Angle.Zero, at + up * Feet, faces);
        }
    }
}
