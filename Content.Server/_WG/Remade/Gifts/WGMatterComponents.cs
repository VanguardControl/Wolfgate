namespace Content.Server._WG.Remade.Gifts;

/// <summary>
/// A material silo holding stock a Monolith made, or that a faction was sold. That stock is worth nothing and won't come
/// out as sheets.
/// </summary>
[RegisterComponent]
public sealed partial class WGMatterStockComponent : Component
{
    /// <summary>Units of each material, by id, that came in this way and nothing has used yet.</summary>
    [ViewVariables]
    public Dictionary<string, int> Tainted = new();

    /// <summary>Such units a machine has just drawn, waiting for the lathe that asked to claim them.</summary>
    [ViewVariables]
    public int Pending;

    /// <summary>An ejection of clean material is under way, so the draw it makes isn't a print.</summary>
    [ViewVariables]
    public bool Ejecting;

    /// <summary>What someone who tries to take the stock out as sheets is told.</summary>
    [DataField]
    public Robust.Shared.Localization.LocId NoEject = "wg-matter-no-eject";

    /// <summary>What examining a print made from the stock says about why it won't sell.</summary>
    [DataField]
    public Robust.Shared.Localization.LocId PrintExamine = "wg-noresale-examine";
}

/// <summary>A lathe whose current print came from Monolith-made or sold stock: what it makes can't be sold.</summary>
[RegisterComponent]
public sealed partial class WGMatterPrintComponent : Component
{
    /// <summary>What examining the print says about why.</summary>
    [DataField]
    public Robust.Shared.Localization.LocId Examine = "wg-noresale-examine";
}

/// <summary>Worth nothing to any buyer.</summary>
[RegisterComponent]
public sealed partial class WGNoResaleComponent : Component
{
    /// <summary>What examining it says about why.</summary>
    [DataField]
    public Robust.Shared.Localization.LocId Examine = "wg-noresale-examine";
}

/// <summary>Raised by the material storage's eject handler before it takes material out, so Monolith-made stock can refuse.</summary>
[ByRefEvent]
public record struct WGMatterEjectAttemptEvent(EntityUid User, EntityUid Storage, string Material, int Volume)
{
    public bool Cancelled;
}

/// <summary>Raised on a lathe for each item it prints.</summary>
[ByRefEvent]
public readonly record struct WGLatheProducedEvent(EntityUid Product);

/// <summary>Raised on a lathe that has just put a recipe's material result into storage, such as smelted sheets.</summary>
[ByRefEvent]
public readonly record struct WGLatheStoredEvent(IReadOnlyDictionary<Robust.Shared.Prototypes.ProtoId<Content.Shared.Materials.MaterialPrototype>, int> Materials);

/// <summary>Raised on a flatpacker that has just made a flatpack from its materials.</summary>
[ByRefEvent]
public readonly record struct WGFlatpackMadeEvent(EntityUid Flatpack);
