using Content.Shared._WG.Shipyard;
using Content.Shared.Access.Components;

namespace Content.Shared.Access.Systems;

public abstract partial class SharedIdCardSystem
{
    /// <summary>The ID in an item, as <see cref="TryGetIdCard"/> finds it, unless it is a ship's deed card, which is nobody's ID.</summary>
    private bool WGTryGetIdentityCard(EntityUid item, out Entity<IdCardComponent> idCard)
    {
        if (TryGetIdCard(item, out idCard) && !HasComp<WGShipDeedCardComponent>(idCard))
            return true;

        idCard = default;
        return false;
    }
}
