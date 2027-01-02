using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Land;

/// <summary>What a marked place in one of the Shard's buildings is for.</summary>
public enum WGCathedralPostKind : byte
{
    /// <summary>An altar. A relic that belongs to a chapel lies on its altar.</summary>
    Altar,

    /// <summary>A case in the Reliquary, for a relic.</summary>
    Case,

    /// <summary>A seat of the congregation's.</summary>
    Seat,

    /// <summary>A seat that is kept, beside the aisle.</summary>
    KeptSeat,

    /// <summary>Where the Precentor stands.</summary>
    Precentor,

    /// <summary>Where a chapel's keeper belongs.</summary>
    Keeper,

    /// <summary>Where a keeper goes on their round, in the order of its numbers.</summary>
    Station,

    /// <summary>A piece of something a chapel hangs on; its number says of which.</summary>
    Part,

    /// <summary>The door of a cell.</summary>
    CellDoor,

    /// <summary>In a cell, where somebody could be kept.</summary>
    Captive,

    /// <summary>A stair up.</summary>
    Stair,

    /// <summary>Where a portrait of somebody the Choir know hangs.</summary>
    Portrait,

    /// <summary>What hangs from a chapel's parts.</summary>
    Hung,

    /// <summary>Where one of those who play the crew of the Wrong Station stands; its number says whom.</summary>
    Player,

    /// <summary>What the Wrong Station's shop has for sale.</summary>
    Goods,
}

/// <summary>Marks a place in one of the Shard's map files that something is looked for at.</summary>
[RegisterComponent, Access(typeof(WGCathedralLandSystem), Other = AccessPermissions.Read)]
public sealed partial class WGCathedralPostComponent : Component
{
    /// <summary>What it is the place of.</summary>
    [DataField(required: true)]
    public WGCathedralPostKind Kind;

    /// <summary>Which of several it belongs to, from 1: the chains of one bell, the hinges of one gate.</summary>
    [DataField]
    public int Number;

    /// <summary>It only marks its tile, and goes once that is known.</summary>
    [DataField]
    public bool Marker;

    /// <summary>What is hung up near the mark, over a hole: in a map file nothing can stand where there is no floor.</summary>
    [DataField]
    public EntProtoId? Hangs;

    /// <summary>Tiles from the mark to what hangs, as the map is drawn.</summary>
    [DataField]
    public Vector2i Over;
}

/// <summary>One marked place: the building and the storey it is in, and what stands there if it isn't bare floor.</summary>
public readonly record struct WGCathedralPost(string Building, WGCathedralPostKind Kind, int Number, int Storey, EntityUid Grid, Vector2i Tile, EntityUid? Entity);
