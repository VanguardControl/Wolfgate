using System.Linq;
using Content.Shared._WG.Modsuits;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// A character's bonded suit: what the creator asks to own, and what the server says it owns. The client sets
/// <see cref="Wanted"/>, <see cref="Plates"/> and <see cref="Plate"/>; a save settles them against the stored copy
/// (<c>SettleBondedSuit</c>), which alone sets the rest.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class WGBondedSuit : IEquatable<WGBondedSuit>
{
    /// <summary>Whether the creator asks to own one.</summary>
    [DataField]
    public bool Wanted;

    /// <summary>The plates beyond Standard the creator asks to own.</summary>
    [DataField]
    public List<ProtoId<ModPatternPrototype>> Plates = new();

    /// <summary>The plate it is brought in where no faction plate is picked; null for Standard.</summary>
    [DataField]
    public ProtoId<ModPatternPrototype>? Plate;

    /// <summary>Whether the character owns one. Only the server sets it.</summary>
    [DataField]
    public bool Owned;

    /// <summary>The plates beyond Standard the character owns. Only the server sets them.</summary>
    [DataField]
    public List<ProtoId<ModPatternPrototype>> OwnedPlates = new();

    /// <summary>The removable modules it ended its last safe round with, installed when it is next brought in.</summary>
    [DataField]
    public List<EntProtoId> Modules = new();

    /// <summary>
    /// Times its Protean has starved, over every round, less one for each round it ended fed; enough of them lapse the
    /// purchase.
    /// </summary>
    [DataField]
    public int Neglect;

    /// <summary>Whether the suit came by wearing someone else's, not by paying, so it sells back for nothing.</summary>
    [DataField]
    public bool Found;

    /// <summary>The owned plates that came the same way.</summary>
    [DataField]
    public List<ProtoId<ModPatternPrototype>> FoundPlates = new();

    /// <summary>
    /// The last suit the character lost to a lapse, a freeing or a theft, for staff to give back; empty for none. See
    /// <see cref="WGBondedSuitRules.Restored"/>.
    /// </summary>
    [DataField]
    public string Lost = "";

    public WGBondedSuit Clone()
    {
        return new WGBondedSuit
        {
            Wanted = Wanted,
            Plates = new List<ProtoId<ModPatternPrototype>>(Plates),
            Plate = Plate,
            Owned = Owned,
            OwnedPlates = new List<ProtoId<ModPatternPrototype>>(OwnedPlates),
            Modules = new List<EntProtoId>(Modules),
            Neglect = Neglect,
            Found = Found,
            FoundPlates = new List<ProtoId<ModPatternPrototype>>(FoundPlates),
            Lost = Lost,
        };
    }

    /// <summary>The owned state alone, as stored: what it asks for is what it owns.</summary>
    public WGBondedSuit AsOwned()
    {
        var copy = Clone();
        copy.Wanted = Owned;
        copy.Plates = new List<ProtoId<ModPatternPrototype>>(OwnedPlates);
        if (!Owned)
            copy.Plate = null;
        return copy;
    }

    public bool Equals(WGBondedSuit? other)
    {
        return other != null
               && Wanted == other.Wanted
               && Plates.SequenceEqual(other.Plates)
               && Plate == other.Plate
               && Owned == other.Owned
               && OwnedPlates.SequenceEqual(other.OwnedPlates)
               && Modules.SequenceEqual(other.Modules)
               && Neglect == other.Neglect
               && Found == other.Found
               && FoundPlates.SequenceEqual(other.FoundPlates)
               && Lost == other.Lost;
    }

    public override bool Equals(object? obj)
    {
        return obj is WGBondedSuit other && Equals(other);
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Wanted);
        hash.Add(Plate);
        hash.Add(Owned);
        hash.Add(Neglect);
        hash.Add(Found);
        hash.Add(Lost);
        foreach (var plate in Plates)
            hash.Add(plate);
        foreach (var plate in OwnedPlates)
            hash.Add(plate);
        foreach (var plate in FoundPlates)
            hash.Add(plate);
        foreach (var module in Modules)
            hash.Add(module);
        return hash.ToHashCode();
    }
}
