using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server._WG.BoltedResearch;

/// <summary>A research machine that belongs where it was mapped: nothing deletes it, pulses it or moves it off its spot.</summary>
[RegisterComponent, Access(typeof(WGBoltedResearchSystem))]
public sealed partial class WGBoltedResearchComponent : Component
{
    /// <summary>The grid it was on at map init; null if it wasn't bolted to one, and then it is put nowhere.</summary>
    public EntityUid? Grid;

    public Vector2i Indices;

    public Vector2 Position;

    public Angle Rotation;

    /// <summary>The floor it stood on, laid back whenever its tile is empty.</summary>
    public Tile Floor;
}
