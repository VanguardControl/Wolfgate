using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Cathedral.People;

/// <summary>What bears the number of one of the folk.</summary>
public enum WGFolkAs : byte
{
    /// <summary>Somebody without a body of their own, whom each client draws whole.</summary>
    Drawn,

    /// <summary>Somebody with a body of their own. Only as they are sung are they drawn by their number.</summary>
    Body,

    /// <summary>A seat that is theirs. As it is sung they are in it, whoever sits there as it is.</summary>
    Seat,

    /// <summary>Something they mind. As it is sung they stand beside it, with their eyes on it.</summary>
    Minds,
}

/// <summary>Which of the folk of a place this is, or whose seat it is.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGFolkComponent : Component
{
    [DataField, AutoNetworkedField]
    public ProtoId<WGFolkSetPrototype> Set = "WGFolkShard";

    [DataField, AutoNetworkedField]
    public WGFolkAs As;

    /// <summary>Which of them. Below 0 it is whoever belongs to the tile.</summary>
    [DataField, AutoNetworkedField]
    public int Number = -1;

    /// <summary>Whoever has this seat is on their feet, and it is empty as it is sung too.</summary>
    [DataField, AutoNetworkedField]
    public bool Away;
}
