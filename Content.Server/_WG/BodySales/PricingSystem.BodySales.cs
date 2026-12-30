using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Robust.Shared.Containers;

namespace Content.Server.Cargo.Systems;

/// <summary>
/// A whole body sells wholesale: its own price and its limbs and organs count at <see cref="WgBodyWholesale"/>, while
/// what it wears and carries keeps its price. Organs and limbs taken out of it sell in full.
/// </summary>
public sealed partial class PricingSystem
{
    /// <summary>Share of their price a body and the limbs and organs still in it sell for.</summary>
    public const double WgBodyWholesale = 0.5;

    /// <summary>Share of its own price an entity sells for: wholesale for a body.</summary>
    private double WgBodyShare(EntityUid uid)
    {
        return HasComp<BodyComponent>(uid) ? WgBodyWholesale : 1;
    }

    /// <summary>Share of their price the contents of one of an entity's containers sell for: wholesale for a body's limbs and organs.</summary>
    private double WgBodyShare(EntityUid uid, BaseContainer container)
    {
        return container.ID == SharedBodySystem.BodyRootContainerId && HasComp<BodyComponent>(uid) ? WgBodyWholesale : 1;
    }
}
