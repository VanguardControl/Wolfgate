using Content.Shared._NF.Shipyard.Components;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>
/// The deed of a mapping session's live test, so console locks work in one. In the shipyard partial because the deed
/// is access-restricted to it.
/// </summary>
public sealed partial class ShipyardSystem
{
    /// <summary>
    /// Writes a live test ship's deed on the ship or on a tester's ID card. Nothing else of a purchase happens: no
    /// ownership, station, records, ship access or FTL lock.
    /// </summary>
    public void WGWriteTestDeed(EntityUid holder, EntityUid ship, string owner)
    {
        var deed = EnsureComp<ShuttleDeedComponent>(holder);
        AssignShuttleDeedProperties(deed, ship, Name(ship), owner, false);
        if (holder != ship)
            deed.DeedHolder = holder;

        Dirty(holder, deed);
    }
}
