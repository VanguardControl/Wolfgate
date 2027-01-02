using System.Linq;
using System.Numerics;
using Content.Client._CE.ZLevels.Core;
using Content.Client.Parallax;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.Undergrowth;
using Content.Shared.Parallax.Biomes;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Map.Enumerators;
using Robust.Shared.Utility;

namespace Content.Client._WG.Undergrowth;

/// <summary>Grows a biome's <see cref="WGUndergrowthComponent"/> plants round the view, from the same noise the server has.</summary>
public sealed partial class WGUndergrowthVisualsSystem : EntitySystem
{
    /// <summary>Tiles to a side of what is grown at once.</summary>
    private const int Side = WGUndergrowthBareComponent.Side;

    /// <summary>Tiles beyond the view that are grown, and how many more before they go again.</summary>
    private const float Beyond = 3f, Leave = 6f;

    /// <summary>Squares grown in one frame at the most, and tiles the view goes in one if whoever has it was put down elsewhere.</summary>
    private const int MostAtOnce = 3;
    private const float Moved = 8f;

    /// <summary>How many storeys down can be seen.</summary>
    private const int Storeys = 3;

    /// <summary>Seconds between two looks at which plants a hull stands on.</summary>
    private const float HullsEvery = 0.5f;

    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private CEClientZLevelsSystem _levels = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGUndergrowthSystem _undergrowth = default!;
    [Dependency] private EntityQuery<BiomeComponent> _biomes = default!;
    [Dependency] private EntityQuery<CEZMapComponent> _layers = default!;
    [Dependency] private EntityQuery<MapGridComponent> _grids = default!;

    private readonly Dictionary<(EntityUid Map, Vector2i Square), List<EntityUid>> _grown = new();
    private readonly HashSet<EntityUid> _seen = new();
    private readonly List<(EntityUid Map, Vector2i Square)> _gone = new();
    private readonly List<EntityUid> _down = new();

    /// <summary>Squares with a hull over them, now and at the last look.</summary>
    private HashSet<(EntityUid Map, Vector2i Square)> _under = new(), _were = new();
    private List<Entity<MapGridComponent>> _hulls = new();
    private float _nextHulls;

    /// <summary>The middle of the view at the last look.</summary>
    private Vector2 _looked;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(EyeSystem));
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
        SubscribeLocalEvent<AnchorStateChangedEvent>(OnAnchored);
        SubscribeLocalEvent<WGUndergrowthBareComponent, AfterAutoHandleStateEvent>(OnBare);
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _grown.Clear();
    }

    private void OnBare(Entity<WGUndergrowthBareComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        foreach (var key in _grown.Keys.Where(key => key.Map == ent.Owner).ToList())
        {
            Clear(key);
        }
    }

    /// <summary>Nothing grows through what has been put down on it, or has only now come into sight.</summary>
    private void OnAnchored(ref AnchorStateChangedEvent args)
    {
        if (_grown.Count == 0 || !args.Anchored || args.Transform.GridUid is not { } grid || HasComp<WGUndergrowthComponent>(args.Entity))
            return;

        var tile = args.Transform.LocalPosition.Floored();
        if (!_grown.TryGetValue((grid, SharedMapSystem.GetChunkIndices(tile, Side)), out var plants))
            return;

        for (var i = plants.Count - 1; i >= 0; i--)
        {
            if (Transform(plants[i]).LocalPosition.Floored() != tile)
                continue;

            QueueDel(plants[i]);
            plants.RemoveSwap(i);
        }
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        if (_grown.Count == 0)
            return;

        // It is grown again from the new floor on the next frame.
        foreach (var change in args.Changes)
        {
            Clear((args.Entity, SharedMapSystem.GetChunkIndices(change.GridIndices, Side)));
        }
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _seen.Clear();
        _down.Clear();
        if (_maps.TryGetMap(_eye.CurrentEye.Position.MapId, out var map))
        {
            Add(map.Value);
            if (_layers.TryComp(map, out var layer))
            {
                for (var down = 1; down <= Storeys && _levels.TryMapOffset((map.Value, layer), -down, out var below); down++)
                {
                    Add(below);
                }
            }
        }

        if (_down.Count == 0 && _grown.Count == 0 || !TryGetViewBox(out var view))
            return;

        // Round somebody who has been put down elsewhere it all has to be there at once.
        var most = (view.Center - _looked).LengthSquared() > Moved * Moved ? int.MaxValue : MostAtOnce;
        _looked = view.Center;
        foreach (var level in _down)
        {
            Look(level, view, most);
        }

        if (_grown.Count == 0)
            return;

        var keep = view.Enlarged(Beyond + Leave);
        _gone.Clear();
        foreach (var key in _grown.Keys)
        {
            if (!_seen.Contains(key.Map) || !keep.Intersects(Box2.FromDimensions(key.Square * Side, new Vector2(Side))))
                _gone.Add(key);
        }

        foreach (var key in _gone)
        {
            Clear(key);
        }

        // Only now, as the plants of a map that has been deleted went with it.
        _nextHulls -= frameTime;
        if (_nextHulls > 0f)
            return;

        _nextHulls = HullsEvery;
        Cover(view);
    }

    private void Add(EntityUid map)
    {
        if (_biomes.TryComp(map, out var biome) && _undergrowth.HasAny(biome.Layers))
            _down.Add(map);
    }

    /// <summary>The world box round the main viewport. False on a frame in which its corners make no sense, as when the player changes bodies.</summary>
    private bool TryGetViewBox(out Box2 view)
    {
        view = default;
        if (_eye.MainViewport is not Control viewport)
            return false;

        var size = (Vector2) viewport.PixelSize;
        var (a, b) = (_eye.ScreenToMap(Vector2.Zero).Position, _eye.ScreenToMap(size).Position);
        var (c, d) = (_eye.ScreenToMap(new Vector2(size.X, 0f)).Position, _eye.ScreenToMap(new Vector2(0f, size.Y)).Position);
        var min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
        var max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
        if (!float.IsFinite(min.X) || !float.IsFinite(min.Y) || !float.IsFinite(max.X) || !float.IsFinite(max.Y))
            return false;

        view = new Box2(min, max);
        return true;
    }

    /// <summary>Hides the plants that a hull stands on, and shows them again once she has gone.</summary>
    private void Cover(Box2 view)
    {
        (_were, _under) = (_under, _were);
        _under.Clear();
        foreach (var map in _seen)
        {
            _hulls.Clear();
            _maps.FindGridsIntersecting(Transform(map).MapID, view.Enlarged(Beyond), ref _hulls, approx: true, includeMap: false);
            foreach (var hull in _hulls)
            {
                var squares = new ChunkIndicesEnumerator(_transform.GetWorldMatrix(hull).TransformBox(hull.Comp.LocalAABB), Side);
                while (squares.MoveNext(out var square))
                {
                    if (_grown.ContainsKey((map, square.Value)))
                        _under.Add((map, square.Value));
                }
            }
        }

        foreach (var key in _under.Union(_were))
        {
            if (!_grown.TryGetValue(key, out var plants))
                continue;

            foreach (var plant in plants)
            {
                _sprite.SetVisible(plant, !_under.Contains(key) || !IsUnderHull(key.Map, _transform.GetMapCoordinates(plant)));
            }
        }
    }

    private bool IsUnderHull(EntityUid map, MapCoordinates at)
    {
        return _maps.TryFindGridAt(at, out var grid, out var hull) && grid != map
               && _maps.TryGetTileRef(grid, hull, _maps.MapToGrid(grid, at).Position.Floored(), out var deck) && !deck.Tile.IsEmpty;
    }

    /// <summary>Grows some of what a map has in view and hasn't been grown yet.</summary>
    public void Look(EntityUid map, Box2 view, int most = MostAtOnce)
    {
        if (!_biomes.TryComp(map, out var biome) || !_grids.TryComp(map, out var grid))
            return;

        _seen.Add(map);
        var made = 0;
        var squares = new ChunkIndicesEnumerator(view.Enlarged(Beyond), Side);
        while (made < most && squares.MoveNext(out var square))
        {
            if (_grown.ContainsKey((map, square.Value)))
                continue;

            _grown[(map, square.Value)] = Grow((map, biome, grid), square.Value * Side);
            made++;
        }
    }

    private List<EntityUid> Grow(Entity<BiomeComponent, MapGridComponent> map, Vector2i corner)
    {
        var plants = new List<EntityUid>();
        var bare = CompOrNull<WGUndergrowthBareComponent>(map)?.Bare.GetValueOrDefault(corner / Side) ?? 0ul;
        for (var x = 0; x < Side; x++)
        for (var y = 0; y < Side; y++)
        {
            // A floor that hasn't come yet is grown once it has.
            var tile = corner + new Vector2i(x, y);
            if ((bare & WGUndergrowthBareComponent.Bit(x, y)) != 0 || !_maps.TryGetTileRef(map, map.Comp2, tile, out var floor) || floor.Tile.IsEmpty
                || !_biome.TryGetEntity(tile, map.Comp1, (map, map.Comp2), out var proto) || !_undergrowth.IsUndergrowth(proto)
                || _maps.GetAnchoredEntities(map, map.Comp2, tile).MoveNext(out _))
                continue;

            plants.Add(SpawnAttachedTo(proto, _maps.GridTileToLocal(map, map.Comp2, tile)));
        }

        return plants;
    }

    private void Clear((EntityUid Map, Vector2i Square) key)
    {
        if (!_grown.Remove(key, out var plants))
            return;

        foreach (var plant in plants)
        {
            Del(plant);
        }
    }
}
