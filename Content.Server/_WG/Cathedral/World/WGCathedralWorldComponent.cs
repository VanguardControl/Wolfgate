using System.Numerics;
using Content.Shared._WG.Cathedral;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.World;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.World;

/// <summary>On the Shard's gate, deep in the Coda: which world is behind it, where that is now and when it next moves.</summary>
[RegisterComponent, Access(typeof(WGCathedralWorldSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralWorldComponent : Component
{
    [DataField]
    public ProtoId<WGCathedralPrototype> Cathedral = "WGCathedral";

    [ViewVariables]
    public WGCathedralPhase Phase = WGCathedralPhase.Under;

    /// <summary>When the phase next changes or, while it tolls, when the next bell is struck. Always on a stroke.</summary>
    [ViewVariables]
    public TimeSpan Next;

    /// <summary>The sector map it rises in.</summary>
    [ViewVariables]
    public EntityUid Sector;

    /// <summary>The rift that leads to its pocket.</summary>
    [ViewVariables]
    public EntityUid Rift;

    /// <summary>Its place in the pocket, once the pocket is open.</summary>
    [ViewVariables]
    public EntityUid? PocketBody;

    /// <summary>Its place in the sector, while it is up.</summary>
    [ViewVariables]
    public EntityUid? SectorBody;

    /// <summary>The levels of the world itself, once they are made.</summary>
    [ViewVariables]
    public EntityUid? Network;

    /// <summary>Where it rises, or rose, in the sector.</summary>
    [ViewVariables]
    public Vector2? Spot;

    /// <summary>Set to have the world act as if so many people were playing and on it (<see cref="WGCathedralCrowd"/>).</summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public int? Crowd;

    /// <summary>A spot somebody has chosen for its next rising: that, or the nearest to it that will do.</summary>
    [ViewVariables]
    public Vector2? Chosen;

    /// <summary>Whether it was the Choir who settled on that spot. If not, it is where somebody has been told that it rises.</summary>
    [ViewVariables]
    public bool Planned;

    /// <summary>How long it stays this time; settled when it begins to toll, so what everyone was told holds.</summary>
    [ViewVariables]
    public TimeSpan Stay;

    [ViewVariables]
    public TimeSpan Rose;

    [ViewVariables]
    public TimeSpan Sinks;

    /// <summary>How much longer it stays than it was to when it rose.</summary>
    [ViewVariables]
    public TimeSpan Later;

    /// <summary>Bells struck so far, and strokes waited for the ground to be ready.</summary>
    [ViewVariables]
    public int Bells;

    [ViewVariables]
    public int Late;

    /// <summary>The feast this rising keeps, settled as it begins to toll, and those of this round, oldest first.</summary>
    [ViewVariables]
    public ProtoId<WGCathedralFeastPrototype>? Feast;

    [ViewVariables]
    public List<string> Kept = new();

    /// <summary>The last few of the round before, which wait until the others have had their turn.</summary>
    [ViewVariables]
    public List<string> Before = new();

    /// <summary>The feast somebody has asked the next rising to keep.</summary>
    [ViewVariables]
    public ProtoId<WGCathedralFeastPrototype>? AskedFor;

    /// <summary>Times it has risen.</summary>
    [ViewVariables]
    public int Rises;
}

/// <summary>On the Shard's rift: the gate it belongs to.</summary>
[RegisterComponent, Access(typeof(WGCathedralWorldSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralRiftComponent : Component
{
    [ViewVariables]
    public EntityUid Gate;
}

/// <summary>Raised broadcast as the Shard passes from one phase to the next.</summary>
[ByRefEvent]
public readonly record struct WGCathedralPhaseEvent(Entity<WGCathedralWorldComponent> World, WGCathedralPhase From);

/// <summary>Raised broadcast when the time it next rises or sinks at has moved, with no change of phase.</summary>
[ByRefEvent]
public readonly record struct WGCathedralMovedEvent(Entity<WGCathedralWorldComponent> World);

/// <summary>Raised broadcast at each bell before it rises, the last of them as it arrives.</summary>
[ByRefEvent]
public readonly record struct WGCathedralBellEvent(Entity<WGCathedralWorldComponent> World, int Bell);

/// <summary>Raised broadcast once the Shard's levels have been made, while its ground is still forming.</summary>
[ByRefEvent]
public readonly record struct WGCathedralMadeEvent(Entity<WGCathedralWorldComponent> World);
