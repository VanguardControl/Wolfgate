using System.Numerics;
using Content.Client._WG.Cathedral.Procession;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.Strange;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Cathedral.Sight;

/// <summary>The Shard's ground as it is sung, over the ground as it is. It comes up in patches as there is more of it to see.</summary>
public sealed partial class WGCathedralSungOverlay : Overlay
{
    /// <summary>How much further on the sight has to be for a tile to have come up wholly.</summary>
    private const float Edge = 0.08f;

    private const int Pixels = 32;

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;

    private readonly Dictionary<int, Ground> _grounds = new();
    private readonly List<(Vector2i Tile, Ground Ground, float Alpha)> _grown = new();
    private readonly Dictionary<Vector2i, (Ground Ground, float Alpha)> _laid = new();

    /// <summary>The ways a fringe hangs, and how far each is turned from hanging down.</summary>
    private static readonly (Vector2i Way, Angle Turn)[] Sides =
    {
        (Vector2i.Down, Angle.Zero),
        (Vector2i.Right, Angle.FromDegrees(90)),
        (Vector2i.Up, Angle.FromDegrees(180)),
        (Vector2i.Left, Angle.FromDegrees(270)),
    };

    /// <summary>A kind of tile, ready to be drawn.</summary>
    private sealed record Ground(Texture Texture, int Variants, Color Color, Texture[] Fringe, bool Yields, Texture[] Grows, float Thick);

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public WGCathedralSungOverlay()
    {
        IoCManager.InjectDependencies(this);
        // Over the decals, under the stones.
        ZIndex = 1;
        _proto.PrototypesReloaded += OnReloaded;
    }

    protected override void DisposeBehavior()
    {
        _proto.PrototypesReloaded -= OnReloaded;
        base.DisposeBehavior();
    }

    private void OnReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGCathedralSungPrototype>())
            _grounds.Clear();
    }

    /// <summary>How far a tile of the ground has turned, 0 to 1. Along the Long Road its copies turn with it.</summary>
    public static float Turned(Vector2i tile, WGCathedralLayerComponent layer, float amount)
    {
        return Math.Clamp((amount - WGCathedralSight.Ground(WGLongRoad.Source(tile, layer.Centre, layer.LongRoad))) / Edge, 0f, 1f);
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _entities.System<WGCathedralSightSystem>().Amount > 0f && _entities.HasComponent<WGCathedralLayerComponent>(args.MapUid);
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_entities.TryGetComponent<MapGridComponent>(args.MapUid, out var grid) || !_entities.TryGetComponent<WGCathedralLayerComponent>(args.MapUid, out var layer))
            return;

        // What is picked by the number of a tile is the same by each third of the road that repeats.
        Vector2i Own(Vector2i tile) => WGLongRoad.Source(tile, layer.Centre, layer.LongRoad);

        if (_grounds.Count == 0)
            Load();

        var amount = _entities.System<WGCathedralSightSystem>().Amount;
        var maps = _entities.System<SharedMapSystem>();
        var handle = args.WorldHandle;
        _grown.Clear();
        _laid.Clear();
        foreach (var tile in maps.GetTilesIntersecting(args.MapUid, grid, args.WorldAABB.Enlarged(1f)))
        {
            if (!_grounds.TryGetValue(tile.Tile.TypeId, out var ground))
                continue;

            var alpha = Turned(tile.GridIndices, layer, amount);
            if (alpha <= 0f)
                continue;

            var own = Own(tile.GridIndices);
            var variant = (int) (WGCathedralSight.Share(own.X, own.Y) * ground.Variants);
            handle.DrawTextureRectRegion(ground.Texture, Box2.FromDimensions(tile.X, tile.Y, 1f, 1f), ground.Color.WithAlpha(alpha),
                UIBox2.FromDimensions(variant * Pixels, 0, Pixels, Pixels));
            _laid[tile.GridIndices] = (ground, alpha);
            if (ground.Grows.Length > 0 && WGCathedralSight.Share(own.Y, own.X + 31) < ground.Thick)
                _grown.Add((tile.GridIndices, ground, alpha));
        }

        foreach (var (tile, (ground, alpha)) in _laid)
        {
            if (ground.Fringe.Length == 0)
                continue;

            var own = Own(tile);
            for (var i = 0; i < Sides.Length; i++)
            {
                var (way, side) = Sides[i];
                var next = tile + way;
                if (!_laid.TryGetValue(next, out var other) || other.Ground.Texture == ground.Texture || ground.Yields && other.Ground.Fringe.Length > 0)
                    continue;

                var fringe = ground.Fringe[(int) (WGCathedralSight.Share(own.X * 4 + i, own.Y) * ground.Fringe.Length)];
                handle.SetTransform(Matrix3x2.Multiply(Matrix3Helpers.CreateRotation(side), Matrix3Helpers.CreateTranslation(new Vector2(next.X + 0.5f, next.Y + 0.5f))));
                handle.DrawTextureRect(fringe, Box2.CenteredAround(Vector2.Zero, Vector2.One), ground.Color.WithAlpha(Math.Min(alpha, other.Alpha)));
            }
        }

        // What is nearer the bottom of the screen stands in front.
        var turn = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        var up = (-turn).RotateVec(Vector2.UnitY);
        _grown.Sort((a, b) => Vector2.Dot(b.Tile, up).CompareTo(Vector2.Dot(a.Tile, up)));
        var upright = Matrix3Helpers.CreateRotation(-turn);
        foreach (var (tile, ground, alpha) in _grown)
        {
            var own = Own(tile);
            var pick = WGCathedralSight.Share(own.X + 7, own.Y);
            var plant = ground.Grows[Math.Min(ground.Grows.Length - 1, (int) (pick * ground.Grows.Length))];
            var size = plant.Size / (float) Pixels;
            var off = new Vector2(WGCathedralSight.Share(own.X, own.Y + 3) - 0.5f, WGCathedralSight.Share(own.X + 5, own.Y) - 0.5f) * 0.4f;
            handle.SetTransform(Matrix3x2.Multiply(upright, Matrix3Helpers.CreateTranslation(new Vector2(tile.X + 0.5f, tile.Y + 0.5f) + off)));
            handle.DrawTextureRect(plant, Box2.FromDimensions(new Vector2(-size.X / 2f, -0.5f), size), Color.White.WithAlpha(alpha));
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private void Load()
    {
        if (!_proto.TryIndex<WGCathedralSungPrototype>(WGTwofoldSystem.Look, out var look))
            return;

        var sprites = _entities.System<SpriteSystem>();
        foreach (var (id, tile) in look.Tiles)
        {
            var texture = _cache.GetResource<TextureResource>(tile.Sprite).Texture;
            var fringe = tile.Fringe.ConvertAll(path => _cache.GetResource<TextureResource>(path).Texture).ToArray();
            var grows = tile.Grows.ConvertAll(plant => sprites.Frame0(plant)).ToArray();
            _grounds[_tiles[id].TileId] = new Ground(texture, texture.Width / Pixels, tile.Color, fringe, tile.Yields, grows, tile.Thick);
        }
    }
}

/// <summary>The dark that closes in around whoever has their eyes shut.</summary>
public sealed partial class WGShutEyesOverlay : Overlay
{
    /// <summary>Tiles that can be seen through shut eyes, where there is nothing to be seen, and how far the edge of each reaches.</summary>
    private const float Sees = 6f, Blind = 0.6f, Soft = 3f, Close = 0.8f;

    private const int Segments = 48;
    private static readonly Color Lids = Color.FromHex("#1a100c");

    [Dependency] private IEntityManager _entities = default!;

    private readonly DrawVertexUV2DColor[] _ring = new DrawVertexUV2DColor[(Segments + 1) * 2];

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGShutEyesOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = 6;
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return args.Viewport.Eye != null && _entities.System<WGCathedralSightSystem>().Shut > 0f;
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye)
            return;

        var shut = _entities.System<WGCathedralSightSystem>().Shut;
        var at = eye.Position.Position;
        // Where the song isn't heard it is only dark behind them.
        var dark = _entities.System<WGCathedralHymnSystem>().Amount;
        var soft = MathHelper.Lerp(Soft, Close, dark);
        var lids = MathHelper.Lerp(0.94f, 1f, dark) * shut;
        // They come in from the sides as they shut.
        var open = MathHelper.Lerp(Sees, Blind, dark) + (1f - shut) * 10f;
        Ring(args.WorldHandle, at, open, open + soft, 0f, lids);
        Ring(args.WorldHandle, at, open + soft, 60f, lids, lids);
    }

    private void Ring(DrawingHandleWorld handle, Vector2 at, float inner, float outer, float from, float to)
    {
        for (var i = 0; i <= Segments; i++)
        {
            var way = new Angle(MathF.Tau * i / Segments).ToVec();
            _ring[i * 2] = new DrawVertexUV2DColor(at + way * inner, Lids.WithAlpha(from));
            _ring[i * 2 + 1] = new DrawVertexUV2DColor(at + way * outer, Lids.WithAlpha(to));
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, Texture.White, _ring);
    }
}
