using System.Numerics;
using Content.Shared._WG.Planets;
using Content.Shared.Parallax.Biomes.Layers;
using Robust.Shared.Map.Components;
using Robust.Shared.Noise;

namespace Content.Shared.Parallax.Biomes;

/// <summary>Wolfgate additions to biome generation: the noise copy cache <c>GetNoise</c> reads through, and ground that repeats.</summary>
public abstract partial class SharedBiomeSystem
{
    [Dependency] private WGBiomeNoiseCacheSystem _wgNoiseCache = default!;

    /// <summary>The seeded, cached copy of a layer's noise that generation reads.</summary>
    protected FastNoiseLite WgSeededNoise(FastNoiseLite noise, int seed) => GetNoise(noise, seed);

    /// <summary>The tile whose ground a tile has: its own, unless the ground there is the same several times over.</summary>
    protected static Vector2i WgSource(Vector2i indices, List<IBiomeLayer> layers)
    {
        return layers.Count > 0 && layers[^1] is WGBiomeRepeatLayer repeat ? repeat.Source(indices) : indices;
    }

    /// <summary>Turns a lookup to the tile whose ground a tile has. What has been built there has no say in it. Gives how far off it is.</summary>
    private static Vector2i WgTurn(ref Vector2i indices, ref Entity<MapGridComponent>? grid, List<IBiomeLayer> layers)
    {
        var by = indices - WgSource(indices, layers);
        if (by == Vector2i.Zero)
            return by;

        indices -= by;
        grid = null;
        return by;
    }

    private static void WgMove(List<(string ID, Vector2 Position)> decals, Vector2i by)
    {
        for (var i = 0; by != Vector2i.Zero && i < decals.Count; i++)
        {
            decals[i] = (decals[i].ID, decals[i].Position + by);
        }
    }

    /// <summary>Has a stretch of a planet's ground be the same several times over. Before any of it is laid.</summary>
    public void WgRepeat(Entity<BiomeComponent> ground, WGBiomeRepeatLayer repeat)
    {
        // Last of them, for what a layer grows is picked by its number.
        ground.Comp.Layers.RemoveAll(layer => layer is WGBiomeRepeatLayer);
        ground.Comp.Layers.Add(repeat);
        Dirty(ground);
    }
}
