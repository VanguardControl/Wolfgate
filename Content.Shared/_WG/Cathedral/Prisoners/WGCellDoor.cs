using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Prisoners;

/// <summary>On the door of one of the Shard's cells: whether something holds it shut.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGCellDoorComponent : Component
{
    /// <summary>It is locked, or bolted from the inside. A client doesn't open it before the server has.</summary>
    [DataField, AutoNetworkedField]
    public bool Shut;

    /// <summary>Which cell it is the door of. Server only.</summary>
    [ViewVariables]
    public int Cell = -1;
}

/// <summary>A prisoner has worked the loose bar out of their door.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCellBarDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Somebody has got down through the drain of a cell.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCellDrainDoAfterEvent : SimpleDoAfterEvent;
