using System.Linq;
using Content.Server.Database;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Proteans;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Proteans;

/// <summary>Reads and writes a profile's kept suit in its <c>kept_*</c> columns. Only what it owns is stored.</summary>
public static class WGKeptSuitStore
{
    public static WGKeptSuit FromStored(Profile profile)
    {
        var plates = WGKeptSuitRules.FromStored(profile.KeptPlates).Select(p => new ProtoId<ModPatternPrototype>(p)).ToList();
        var suit = new WGKeptSuit
        {
            Owned = profile.KeptSuit,
            OwnedPlates = plates,
            Plate = string.IsNullOrEmpty(profile.KeptPlate) ? null : (ProtoId<ModPatternPrototype>?) new ProtoId<ModPatternPrototype>(profile.KeptPlate),
            Modules = WGKeptSuitRules.FromStored(profile.KeptModules).Select(m => new EntProtoId(m)).ToList(),
            Neglect = profile.KeptNeglect,
        };

        return suit.AsOwned();
    }

    public static void ToStored(WGKeptSuit suit, Profile profile)
    {
        profile.KeptSuit = suit.Owned;
        profile.KeptPlates = suit.Owned ? WGKeptSuitRules.ToStored(suit.OwnedPlates) : "";
        profile.KeptPlate = suit.Owned ? suit.Plate?.Id ?? "" : "";
        profile.KeptModules = suit.Owned ? WGKeptSuitRules.ToStored(suit.Modules) : "";
        profile.KeptNeglect = suit.Owned ? suit.Neglect : 0;
    }
}
