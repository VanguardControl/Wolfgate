using System.Diagnostics.CodeAnalysis;
using Content.Shared._WG.Modsuits;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Preferences.Loadouts.Effects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// Brings a bonded suit only for a character that owns one, bought in the creator; with <see cref="Plate"/>, only if it
/// owns that plate too. Only a faction's own roles list, or are shown, its plates' loadouts.
/// </summary>
public sealed partial class WGOwnsBondedSuitLoadoutEffect : LoadoutEffect
{
    /// <summary>The plate this loadout brings it in; null for the one picked in the creator.</summary>
    [DataField]
    public ProtoId<ModPatternPrototype>? Plate;

    /// <summary>Faction roles that share a contractor's back group, and so can't bring it in without a faction plate.</summary>
    [DataField]
    public List<ProtoId<RoleLoadoutPrototype>> FactionRoles = new();

    public override bool Validate(HumanoidCharacterProfile profile, RoleLoadout loadout, ICommonSession? session,
        IDependencyCollection collection, [NotNullWhen(false)] out FormattedMessage? reason)
    {
        // Checks what the creator asks for, so one bought in the same save can be picked; the server's settle
        // validates the profile again if the purchase fell through.
        var suit = profile.BondedSuit;
        if (!WGBondedSuitRules.CanOwn(profile.Species))
        {
            reason = FormattedMessage.FromUnformatted(Loc.GetString("wg-bonded-suit-loadout-protean"));
            return false;
        }

        if (FactionRoles.Contains(loadout.Role))
        {
            reason = FormattedMessage.FromUnformatted(Loc.GetString("wg-bonded-suit-loadout-contractor"));
            return false;
        }

        if (!suit.Wanted)
        {
            reason = FormattedMessage.FromUnformatted(Loc.GetString("wg-bonded-suit-loadout-unowned"));
            return false;
        }

        if (Plate is { } plate && !suit.Plates.Contains(plate))
        {
            var proto = collection.Resolve<IPrototypeManager>();
            var name = proto.TryIndex(plate, out var pattern) ? Loc.GetString(pattern.Name) : plate.Id;
            reason = FormattedMessage.FromUnformatted(Loc.GetString("wg-bonded-suit-loadout-plate", ("plate", name)));
            return false;
        }

        reason = null;
        return true;
    }
}
