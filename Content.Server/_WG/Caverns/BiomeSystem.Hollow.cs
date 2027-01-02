using Content.Shared._WG.Caverns;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map.Components;

namespace Content.Server.Parallax;

/// <summary>Leaves out the rock that nobody could see or reach on a map with <see cref="WGHollowRockComponent"/>.</summary>
public sealed partial class BiomeSystem
{
    [Dependency] private EntityQuery<WGHollowRockComponent> _wgHollowQuery = default!;

    /// <summary>How many tiles of rock stand round an opened tile. The second hides the gap while a third is grown.</summary>
    public const int WgRockDepth = 2;

    private readonly bool[] _wgNearOpen = new bool[ChunkSize * ChunkSize];
    private Vector2i _wgHollowChunk;
    private bool _wgHollow;

    /// <summary>Works out which tiles of a chunk about to load lie near an opened one.</summary>
    private void WgBeginHollow(EntityUid map, BiomeComponent biome, Vector2i chunk)
    {
        _wgHollow = _wgHollowQuery.HasComp(map);
        if (!_wgHollow)
            return;

        _wgHollowChunk = chunk;
        Array.Clear(_wgNearOpen);
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        {
            if (!biome.ModifiedTiles.TryGetValue(chunk + new Vector2i(x, y) * ChunkSize, out var opened))
                continue;

            foreach (var tile in opened)
            {
                var at = tile - chunk;
                for (var i = Math.Max(at.X - WgRockDepth, 0); i <= Math.Min(at.X + WgRockDepth, ChunkSize - 1); i++)
                for (var j = Math.Max(at.Y - WgRockDepth, 0); j <= Math.Min(at.Y + WgRockDepth, ChunkSize - 1); j++)
                {
                    _wgNearOpen[i * ChunkSize + j] = true;
                }
            }
        }
    }

    /// <summary>Whether a tile of the chunk being loaded is left without its rock.</summary>
    private bool WgIsHollow(Vector2i index)
    {
        var at = index - _wgHollowChunk;
        return _wgHollow && !_wgNearOpen[at.X * ChunkSize + at.Y];
    }

    /// <summary>Has the rock round a tile that was just opened grown soon.</summary>
    private void WgNoteOpened(EntityUid map, Vector2i index)
    {
        if (!_wgHollowQuery.TryComp(map, out var hollow) || !_biomeQuery.TryComp(map, out var biome))
            return;

        // The rock of a chunk that isn't loaded is worked out as it loads.
        for (var x = -WgRockDepth; x <= WgRockDepth; x += WgRockDepth * 2)
        for (var y = -WgRockDepth; y <= WgRockDepth; y += WgRockDepth * 2)
        {
            if (!WgIsChunkLoaded((map, biome), index + new Vector2i(x, y)))
                continue;

            hollow.Opened.Add(index);
            return;
        }
    }

    /// <summary>Grows the rock that was left out round an opened tile, where its chunk is loaded.</summary>
    public void WgGrowRock(Entity<BiomeComponent, MapGridComponent> biome, Vector2i opened)
    {
        var box = new Box2(opened - new Vector2i(WgRockDepth, WgRockDepth), opened + new Vector2i(WgRockDepth + 1, WgRockDepth + 1));
        WgOccupiedTiles(biome, biome.Comp2, box);
        for (var x = -WgRockDepth; x <= WgRockDepth; x++)
        for (var y = -WgRockDepth; y <= WgRockDepth; y++)
        {
            var index = opened + new Vector2i(x, y);
            var chunk = SharedMapSystem.GetChunkIndices(index, ChunkSize) * ChunkSize;
            if (!biome.Comp1.LoadedEntities.TryGetValue(chunk, out var loaded)
                || WgIsPinned(biome, index)
                || _wgOccupied.Contains(index)
                || HasAnchoredEntity(biome, biome.Comp2, index)
                || !TryGetEntity(index, biome.Comp1, (biome, biome.Comp2), out var rock))
                continue;

            var ent = SpawnAttachedTo(rock, _mapSystem.GridTileToLocal(biome, biome.Comp2, index));
            if (_xformQuery.TryGetComponent(ent, out var xform) && !xform.Anchored)
                _transform.AnchorEntity((ent, xform), (biome.Owner, biome.Comp2), index);

            loaded.Add(ent, index);
        }
    }
}
