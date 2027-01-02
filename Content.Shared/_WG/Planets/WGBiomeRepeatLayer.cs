using Content.Shared.Parallax.Biomes.Layers;
using Robust.Shared.Noise;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Planets;

/// <summary>Has a stretch of a planet's ground be the same several times over (<see cref="WGRepeat"/>). It is the last of a biome's layers and grows nothing itself.</summary>
[Serializable, NetSerializable]
public sealed partial class WGBiomeRepeatLayer : IBiomeLayer
{
    /// <summary>The tile the stretch is measured from.</summary>
    [DataField]
    public Vector2i Origin;

    /// <summary>Tiles from one time to the next.</summary>
    [DataField]
    public Vector2i Step;

    /// <summary>Tiles from the origin at which the first time begins.</summary>
    [DataField]
    public float From;

    /// <summary>How many times it is there.</summary>
    [DataField]
    public int Times = 1;

    /// <summary>Tiles to either side of its middle.</summary>
    [DataField]
    public float Half;

    /// <inheritdoc/>
    public FastNoiseLite Noise { get; } = new();

    /// <inheritdoc/>
    public float Threshold => float.MaxValue;

    /// <inheritdoc/>
    public bool Invert => false;

    /// <summary>The tile whose ground a tile has.</summary>
    public Vector2i Source(Vector2i tile)
    {
        return WGRepeat.Source(tile - Origin, Step, From, Times, Half) + Origin;
    }
}
