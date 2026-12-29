using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.SocialServer;

/// <summary>
/// Makes a point of interest's grid usable as the main station. Has the ID of the <see cref="GameMapPrototype"/> it
/// belongs to, and holds what the map file lacks, so the file stays as it is.
/// </summary>
[Prototype("wgSocialHub")]
public sealed partial class WGSocialHubPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Put on the grid before its station is made. Needs a <c>BecomesStation</c> with the game map's station ID.</summary>
    [DataField(required: true)]
    public ComponentRegistry Components = new();

    /// <summary>What is placed on the grid when it loads.</summary>
    [DataField(required: true)]
    public List<WGSocialFitting> Fittings = new();
}

/// <summary>One kind of entity a hub is given, and the tiles it stands on.</summary>
[DataDefinition]
public sealed partial class WGSocialFitting
{
    [DataField(required: true)]
    public EntProtoId Proto;

    [DataField(required: true)]
    public List<Vector2i> Tiles = new();

    [DataField]
    public Direction Facing = Direction.South;
}
