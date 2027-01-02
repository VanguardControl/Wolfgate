using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Clothing;
using Content.Shared.VendingMachines;
using Robust.Shared.Prototypes;

namespace Content.Server.VendingMachines;

public sealed partial class VendingMachineSystem
{
    /// <summary>True, with a popup and deny, when somebody who isn't Astral asks for an Astral's clothes.</summary>
    private bool WgAstralRefuses(EntityUid vendor, EntityUid customer, string itemId, VendingMachineComponent component)
    {
        if (!WgAstralOnly(itemId) || TryComp<WGPsionComponent>(customer, out var psion) && psion.Astral)
            return false;

        _popupSystem.PopupEntity(Loc.GetString("wg-esper-astral-only"), vendor, customer);
        Deny(vendor, component);
        return true;
    }

    /// <summary>Whether an item in stock is only for an Astral.</summary>
    private bool WgAstralOnly(string itemId)
    {
        return _prototypeManager.TryIndex<EntityPrototype>(itemId, out var proto)
            && proto.HasComp<WGAstralOnlyComponent>(EntityManager.ComponentFactory);
    }
}
