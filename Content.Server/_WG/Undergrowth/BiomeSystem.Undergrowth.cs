using Content.Shared.Parallax.Biomes;
using Content.Shared._WG.Undergrowth;
using Robust.Shared.Map.Components;

namespace Content.Server.Parallax;

/// <summary>Leaves the plants that are only looked at to the clients.</summary>
public sealed partial class BiomeSystem
{
    [Dependency] private WGUndergrowthSystem _wgUndergrowth = default!;

    /// <summary>The chunks of a map in which some tiles are kept as they are.</summary>
    public List<Vector2i> WgPinnedChunks(Entity<BiomeComponent> map) => new(map.Comp.ModifiedTiles.Keys);

    /// <summary>Tells the clients on which of a chunk's pinned tiles they aren't to grow anything.</summary>
    public void WgNoteBare(Entity<BiomeComponent, MapGridComponent> map, Vector2i chunk)
    {
        if (!map.Comp1.ModifiedTiles.TryGetValue(chunk, out var pinned))
            return;

        var bare = EnsureComp<WGUndergrowthBareComponent>(map);
        foreach (var tile in pinned)
        {
            if (!TryGetEntity(tile, map.Comp1, (map, map.Comp2), out var proto) || !_wgUndergrowth.IsUndergrowth(proto))
                continue;

            var square = SharedMapSystem.GetChunkIndices(tile, WGUndergrowthBareComponent.Side);
            var at = tile - square * WGUndergrowthBareComponent.Side;
            bare.Bare[square] = bare.Bare.GetValueOrDefault(square) | WGUndergrowthBareComponent.Bit(at.X, at.Y);
        }

        Dirty(map, bare);
    }
}
