using System.Numerics;
using Content.Shared._WG.Psionics.Lantern;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Lantern;

/// <summary>
/// The Lantern anchor, at any stage of building. Every stage projects six seal marks; the finished one holds a Lattice
/// well while enough Espers stand Still on its seals and nothing is wrong with it. It draws no power.
/// </summary>
[RegisterComponent]
public sealed partial class WGLanternAnchorComponent : Component
{
    /// <summary>Whether this is the finished anchor rather than a construction stage.</summary>
    [DataField]
    public bool Attuned;

    /// <summary>
    /// Where the six seals sit, in tiles from the anchor, clockwise from the north-west. The four corner seals sit on
    /// half tiles, so the six make an even hex round the anchor's row.
    /// </summary>
    [DataField]
    public List<Vector2> SealOffsets = new()
    {
        new(-1, 2.5f), new(2, 2.5f), new(3, 0), new(2, -2.5f), new(-1, -2.5f), new(-2, 0),
    };

    [DataField]
    public EntProtoId SealPrototype = "WGAsfLanternSeal";

    /// <summary>Seals that must be held before it holds anything.</summary>
    [DataField]
    public int Wake = 3;

    /// <summary>Field strength while holding, by seals held from <see cref="Wake"/> up; a primary anchor is 1.</summary>
    [DataField]
    public List<float> Strengths = new() { 0.3f, 0.35f, 0.4f, 0.5f };

    /// <summary>How far round it corruption can't grow while it holds, in metres, by seals held from <see cref="Wake"/> up.</summary>
    [DataField]
    public List<float> Wards = new() { 60f, 90f, 120f, 150f };

    /// <summary>Seconds a seal stays held after its Esper leaves, so a relief can step in.</summary>
    [DataField]
    public float Grace = 5f;

    /// <summary>How close to a seal's centre an Esper must stand, in metres.</summary>
    [DataField]
    public float SealRange = 0.45f;

    /// <summary>Seconds of holding left in the crystal; it burns them only while it holds.</summary>
    [DataField]
    public float Fuel;

    /// <summary>Seconds of holding one shard of exotic matter buys.</summary>
    [DataField]
    public float FuelPerShard = 1200f;

    [DataField]
    public int MaxShards = 6;

    /// <summary>Damage past which the frame can't hold until it is repaired.</summary>
    [DataField]
    public float FaultDamage = 150f;

    /// <summary>Fastest its grid may move and still hold, in metres a second.</summary>
    [DataField]
    public float MaxSpeed = 1f;

    /// <summary>What each held seal feels like to an Esper, in watts. The anchor itself draws nothing.</summary>
    [DataField]
    public float SealWatts = 100_000f;

    /// <summary>What it feels like once it holds a well, in watts.</summary>
    [DataField]
    public float HoldingWatts = 1_000_000f;

    /// <summary>Whether it needs a powered research server on its grid that knows <see cref="Technology"/>.</summary>
    [DataField]
    public bool NeedsResearch = true;

    [DataField]
    public ProtoId<TechnologyPrototype> Technology = "WGAsfLanternAnchor";

    [ViewVariables]
    public List<EntityUid> Seals = new();

    [ViewVariables]
    public int Held;

    [ViewVariables]
    public WGLanternFault Faults;

    [ViewVariables]
    public bool Holding;

    /// <summary>The mode it shows now, so its light changes only when that does.</summary>
    [ViewVariables]
    public WGLanternMode Shown;
}

/// <summary>The one place the Lantern anchor can be built, set down by a mapper and hidden until it is researched.</summary>
[RegisterComponent]
public sealed partial class WGLanternSiteComponent : Component
{
    /// <summary>The bare footing it lays once the research is done; everything else is built from that.</summary>
    [DataField]
    public EntProtoId Plan = "WGAsfLanternAnchorPlan";

    /// <summary>Whether it waits for a research server on its grid to know <see cref="Technology"/>.</summary>
    [DataField]
    public bool NeedsResearch = true;

    [DataField]
    public ProtoId<TechnologyPrototype> Technology = "WGAsfLanternAnchor";

    /// <summary>The discipline it opens on research servers aboard, so the anchor is only on offer where it can stand.</summary>
    [DataField]
    public ProtoId<TechDisciplinePrototype> Discipline = "WGAsfLantern";

    /// <summary>A server is only offered it if it already studies this.</summary>
    [DataField]
    public ProtoId<TechDisciplinePrototype> Beside = "WGAsf";
}

/// <summary>What is stopping a finished Lantern anchor from holding, besides too few Espers.</summary>
[Flags]
public enum WGLanternFault : byte
{
    None = 0,
    Research = 1,
    Supply = 2,
    Engineering = 4,
}

/// <summary>A projected seal where one Esper stands Still to help hold the Lantern anchor.</summary>
[RegisterComponent]
public sealed partial class WGLanternSealComponent : Component
{
    [ViewVariables]
    public EntityUid? Anchor;

    [ViewVariables]
    public int Index;

    /// <summary>Until when it counts as held: while an Esper stands on it, and for the anchor's grace after.</summary>
    [ViewVariables]
    public TimeSpan HeldUntil;

    /// <summary>The last Esper on this seal. Their grace ends if they take another seal on this anchor.</summary>
    [ViewVariables]
    public EntityUid? Holder;

    [ViewVariables]
    public Color Colour;
}
