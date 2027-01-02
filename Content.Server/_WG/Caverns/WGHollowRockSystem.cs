using Content.Server.Parallax;
using Content.Shared._WG.Caverns;
using Content.Shared.Mobs.Components;
using Content.Shared.Parallax.Biomes;
using Robust.Server.Player;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Caverns;

/// <summary>Grows the rock of a <see cref="WGHollowRockComponent"/> map as it is dug into, and round whoever ends up inside it.</summary>
public sealed partial class WGHollowRockSystem : EntitySystem
{
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private EntityQuery<BiomeComponent> _biomes = default!;
    [Dependency] private EntityQuery<MapGridComponent> _grids = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobs = default!;

    /// <summary>How often it looks for somebody inside the rock.</summary>
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5);

    private readonly List<Vector2i> _opened = new();
    private TimeSpan _nextLook;

    public override void Update(float frameTime)
    {
        var look = _timing.CurTime >= _nextLook;
        if (look)
            _nextLook = _timing.CurTime + LookEvery;

        var query = EntityQueryEnumerator<WGHollowRockComponent, BiomeComponent, MapGridComponent>();
        while (query.MoveNext(out var uid, out var hollow, out var biome, out var grid))
        {
            if (look)
                FindBuried((uid, biome, grid));

            if (hollow.Opened.Count == 0)
                continue;

            _opened.Clear();
            _opened.AddRange(hollow.Opened);
            hollow.Opened.Clear();
            foreach (var tile in _opened)
            {
                _biome.WgGrowRock((uid, biome, grid), tile);
            }
        }
    }

    /// <summary>Opens the tile under any player who stands where the rock was left out, such as one who was teleported there.</summary>
    private void FindBuried(Entity<BiomeComponent, MapGridComponent> map)
    {
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } body || !_mobs.HasComp(body))
                continue;

            var xform = Transform(body);
            if (xform.MapUid != map.Owner)
                continue;

            var tile = _maps.LocalToTile(map, map.Comp2, xform.Coordinates);
            if (_biome.WgIsChunkLoaded((map, map.Comp1), tile) && !_biome.WgIsPinned((map, map.Comp1), tile)
                && !_maps.GetAnchoredEntities(map.Owner, map.Comp2, tile).MoveNext(out _))
                _biome.WgPinTiles((map, map.Comp1), [tile]);
        }
    }
}
