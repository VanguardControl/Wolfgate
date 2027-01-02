using System.Numerics;
using Content.Server._Mono.Cleanup;
using Content.Shared._Crescent.SpaceBiomes;
using Content.Shared.Light.Components;
using Content.Shared._WG.Srom;
using Content.Shared.Gravity;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Server._WG.Srom;

public sealed partial class WGSromSystem
{
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedTransformSystem _xform = default!;

    private const int Limit = 48;
    private static readonly string[] Brushes =
    [
        "WGActionSromLotus", "WGActionSromWillow", "WGActionSromLantern", "WGActionSromErase", "WGActionSromTide",
    ];

    private static readonly string[] Waters = ["WGSromLagoon", "WGSromDusk", "WGSromDawn"];

    private sealed class Pool(Sleeper owner, TimeSpan start)
    {
        public readonly Sleeper Host = owner;
        public readonly TimeSpan EnterAt = start;
        public Sleeper? Guest;
        public bool Interrupted;
        public EntityUid? Map;
        public EntityUid Grid;
        public int Palette;
        public ResPath? File;
        public Memory[]? Restore;
        public readonly Dictionary<Vector2i, (EntityUid Entity, Memory Record)> Plants = new();
        public bool Offered;
        public EntityUid? Offering;
        public Memory? Gift;
        public EntityUid? PlaceAction;
    }

    private static EntityCoordinates At(Pool pool, int x, int y) => new(pool.Grid, x + .5f, y + .5f);

    /// <summary>A pool is its own map. Everything made in it dies with the map.</summary>
    private void CreatePool(Pool pool)
    {
        pool.Map = _maps.CreateMap(out var id);
        _maps.SetAmbientLight(id, Color.White);
        pool.Grid = _maps.CreateGridEntity(id).Owner;
        Paint(pool);
        RemComp<ImplicitRoofComponent>(pool.Grid);
        EnsureComp<CleanupImmuneComponent>(pool.Grid);
        _meta.SetEntityName(pool.Grid, Loc.GetString("wg-srom-title"));
        var biome = EnsureComp<SpaceBiomeSourceComponent>(pool.Grid);
        biome.Id = "WGBiomeSrom";
        biome.SwapDistance = null;
        biome.Priority = 100f;
        Dirty(pool.Grid, biome);
        var gravity = EnsureComp<GravityComponent>(pool.Grid);
        gravity.Enabled = gravity.Inherent = true;
        Dirty(pool.Grid, gravity);

        SpawnAttachedTo("WGSromMoon", At(pool, 0, 4));
        foreach (var (x, y) in new[] { (-9, 7), (8, 7), (-8, -8), (10, -6), (0, -9), (-11, 0) })
            SpawnAttachedTo("WGSromReef", At(pool, x, y));
        if (pool.Restore is { } garden)
        {
            foreach (var entry in garden)
                Plant(pool, entry);
            pool.Restore = null;
        }
        else
            FirstGarden(pool);
        for (var i = 0; i < 26; i++)
            SpawnAttachedTo("WGSromGlint", At(pool, (i * 11 % 25) - 12, (i * 7 % 17) - 8));
    }

    private void FirstGarden(Pool pool)
    {
        foreach (var (x, y) in new[] { (-5, 2), (5, 2), (-8, -4), (7, -5), (-12, 6), (11, 7), (-3, -7) })
            Plant(pool, new(x, y), WGSromBrush.Willow);
        foreach (var (x, y) in new[] { (-2, 3), (2, 3), (4, -3), (-4, -3), (-10, 4), (9, 1), (-1, -8) })
            Plant(pool, new(x, y), WGSromBrush.Lantern);
        foreach (var (x, y) in new[] { (-3, 1), (3, -1), (-1, -3), (6, 4), (-6, -2), (-7, 5),
                     (7, -2), (3, 6), (1, -6), (-8, -7), (11, 4), (-12, -4) })
            Plant(pool, new(x, y), WGSromBrush.Lotus);
    }

    private void Paint(Pool pool)
    {
        var tile = _tiles[Waters[pool.Palette]].TileId;
        var floor = new List<(Vector2i, Tile)>();
        for (var x = -21; x <= 21; x++)
        for (var y = -17; y <= 17; y++)
        {
            var variant = (byte) ((x * 7 + y * y + y * x * 3 + 997) & 7);
            floor.Add((new Vector2i(x, y), new Tile(tile, variant: variant)));
        }
        _maps.SetTiles(pool.Grid, Comp<MapGridComponent>(pool.Grid), floor);
    }

    /// <summary>A soft shore with deep water still visible beyond the playable area.</summary>
    private bool Confine(Pool pool, Sleeper who)
    {
        if (who.Avatar is not { } avatar || Transform(avatar).MapUid != pool.Map)
            return false;
        var pos = _xform.ToCoordinates(pool.Grid, _xform.ToMapCoordinates(Transform(avatar).Coordinates)).Position;
        var edge = Vector2.Clamp(pos, new Vector2(-12, -9), new Vector2(13, 10));
        if (pos != edge)
            _xform.SetCoordinates(avatar, new EntityCoordinates(pool.Grid, edge));
        return true;
    }

    private void Tide(Entity<WGSromAvatarComponent> ent, ref WGSromTideEvent args)
    {
        if (args.Handled || FindAvatar(ent.Owner) is not { } pool || pool.Host.Avatar != ent.Owner)
            return;
        pool.Palette = (pool.Palette + 1) % Waters.Length;
        Paint(pool);
        Remember(pool);
        args.Handled = true;
    }

    private void Shape(Entity<WGSromAvatarComponent> ent, ref WGSromShapeEvent args)
    {
        if (args.Handled || FindAvatar(ent.Owner) is not { } pool || pool.Host.Avatar != ent.Owner ||
            !args.Target.IsValid(EntityManager) || !Enabled || pool.Interrupted || !Valid(pool.Host))
            return;
        var destination = _xform.ToMapCoordinates(args.Target);
        if (destination.MapId != Transform(pool.Grid).MapID ||
            !_xform.ToMapCoordinates(Transform(ent.Owner).Coordinates).InRange(destination, 7f))
            return;
        var point = _xform.ToCoordinates(pool.Grid, destination).Position;
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
            return;
        var cell = new Vector2i((int) MathF.Floor(point.X), (int) MathF.Floor(point.Y));
        if (!InGarden(cell.X, cell.Y) || !Enum.IsDefined(args.Brush))
            return;
        if (args.Brush != WGSromBrush.Erase && pool.Plants.Count >= Limit && !pool.Plants.ContainsKey(cell))
        {
            _popup.PopupEntity(Loc.GetString("wg-srom-full"), ent.Owner, ent.Owner);
            return;
        }
        if (args.Brush == WGSromBrush.Place)
        {
            if (!PlaceMemory(pool, ent.Owner, cell))
                return;
        }
        else
        {
            if (args.Brush is not (WGSromBrush.Lotus or WGSromBrush.Willow or WGSromBrush.Lantern or WGSromBrush.Erase))
                return;
            if (pool.Plants.TryGetValue(cell, out var old))
            {
                if (old.Record.Kind == args.Brush)
                    return;
                if (old.Record.Kind is WGSromBrush.Pearl or WGSromBrush.Bloom && args.Brush != WGSromBrush.Erase)
                {
                    _popup.PopupEntity(Loc.GetString("wg-srom-protected"), ent.Owner, ent.Owner);
                    return;
                }
            }
            else if (args.Brush == WGSromBrush.Erase)
                return;
            Plant(pool, cell, args.Brush);
        }
        Remember(pool);
        args.Handled = true;
    }

    private void Plant(Pool pool, Vector2i point, WGSromBrush brush) =>
        Plant(pool, new Memory(point.X, point.Y, brush));

    private void Plant(Pool pool, Memory memory)
    {
        var point = new Vector2i(memory.X, memory.Y);
        if (pool.Plants.Remove(point, out var previous))
            QueueDel(previous.Entity);
        if (memory.Kind != WGSromBrush.Erase)
            pool.Plants[point] = (SpawnMemory(pool, memory), memory);
    }
}
