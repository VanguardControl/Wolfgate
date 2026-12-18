using Content.Shared._Mono.ShipRepair.Components;

namespace Content.Shared._Mono.ShipRepair;

public abstract partial class SharedShipRepairSystem
{
    /// <summary>
    /// Takes a part just rebuilt off its ship's snapshot if its owner paid to record it, as a payment covers one
    /// rebuild. False for the ship's own parts, which stay.
    /// </summary>
    public bool WgSpendCover(EntityUid ship, ShipRepairDataComponent data, ShipRepairChunk chunk, int id)
    {
        if (!chunk.Entities.TryGetValue(id, out var spec) || !spec.WgOnce)
            return false;

        chunk.Entities.Remove(id);
        Dirty(ship, data);
        return true;
    }
}
