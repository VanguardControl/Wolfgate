using Robust.Shared.Prototypes;

namespace Content.Server._NF.GameRule;

public sealed partial class PointOfInterestPrototype
{
    /// <summary>
    /// The point of interest this one is placed across the sector from, at about the same distance from the core. It has to
    /// be placed first: in this one's group if that is "Required", else in a group generated earlier.
    /// </summary>
    [DataField]
    public ProtoId<PointOfInterestPrototype>? OppositeOf { get; private set; }

    /// <summary>
    /// Entities standing on the loaded grid to replace, each with what takes its place, so two points of interest can share
    /// a map file and still have their own staff.
    /// </summary>
    [DataField]
    public Dictionary<EntProtoId, EntProtoId> Swaps { get; private set; } = new();
}
