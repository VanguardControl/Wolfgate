using System.Linq;
using Content.Server.Database;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Proteans;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Proteans;

/// <summary>Reads and writes a profile's bonded suit in its <c>bonded_*</c> columns. Only what it owns, and the last one it lost, is stored.</summary>
public static class WGBondedSuitStore
{
    public static WGBondedSuit FromStored(Profile profile)
    {
        var plates = WGBondedSuitRules.FromStored(profile.BondedPlates).Select(p => new ProtoId<ModPatternPrototype>(p)).ToList();
        var suit = new WGBondedSuit
        {
            Owned = profile.BondedSuit,
            OwnedPlates = plates,
            Plate = string.IsNullOrEmpty(profile.BondedPlate) ? null : (ProtoId<ModPatternPrototype>?) new ProtoId<ModPatternPrototype>(profile.BondedPlate),
            Modules = WGBondedSuitRules.FromStored(profile.BondedModules).Select(m => new EntProtoId(m)).ToList(),
            Neglect = profile.BondedNeglect,
            Found = profile.BondedFound,
            FoundPlates = WGBondedSuitRules.FromStored(profile.BondedFoundPlates).Select(p => new ProtoId<ModPatternPrototype>(p)).ToList(),
            Lost = profile.BondedLost,
        };

        return suit.AsOwned();
    }

    public static void ToStored(WGBondedSuit suit, Profile profile)
    {
        profile.BondedSuit = suit.Owned;
        profile.BondedPlates = suit.Owned ? WGBondedSuitRules.ToStored(suit.OwnedPlates) : "";
        profile.BondedPlate = suit.Owned ? suit.Plate?.Id ?? "" : "";
        profile.BondedModules = suit.Owned ? WGBondedSuitRules.ToStored(suit.Modules) : "";
        profile.BondedNeglect = suit.Owned ? suit.Neglect : 0;
        profile.BondedFound = suit.Owned && suit.Found;
        profile.BondedFoundPlates = suit.Owned ? WGBondedSuitRules.ToStored(suit.FoundPlates) : "";
        profile.BondedLost = suit.Lost;
    }
}
