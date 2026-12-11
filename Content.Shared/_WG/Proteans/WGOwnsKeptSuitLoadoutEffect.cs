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
/// Brings a kept suit only for a character that owns one, bought in the creator; with <see cref="Plate"/>, only if it
/// owns that plate too. A faction plate's loadout is listed only by that faction's roles.
/// </summary>
public sealed partial class WGOwnsKeptSuitLoadoutEffect : LoadoutEffect
{
    /// <summary>The plate this loadout brings it in; null for the one picked in the creator.</summary>
    [DataField]
    public ProtoId<ModPatternPrototype>? Plate;

    public override bool Validate(HumanoidCharacterProfile profile, RoleLoadout loadout, ICommonSession? session,
        IDependencyCollection collection, [NotNullWhen(false)] out FormattedMessage? reason)
    {
        // Checks what the creator asks for, so one bought in the same save can be picked; the server's settle
        // validates the profile again if the purchase fell through.
        var suit = profile.KeptSuit;
        if (!WGKeptSuitRules.CanOwn(profile.Species))
        {
            reason = FormattedMessage.FromUnformatted(Loc.GetString("wg-kept-suit-loadout-protean"));
            return false;
        }

        if (!suit.Wanted)
        {
            reason = FormattedMessage.FromUnformatted(Loc.GetString("wg-kept-suit-loadout-unowned"));
            return false;
        }

        if (Plate is { } plate && !suit.Plates.Contains(plate))
        {
            var proto = collection.Resolve<IPrototypeManager>();
            var name = proto.TryIndex(plate, out var pattern) ? Loc.GetString(pattern.Name) : plate.Id;
            reason = FormattedMessage.FromUnformatted(Loc.GetString("wg-kept-suit-loadout-plate", ("plate", name)));
            return false;
        }

        reason = null;
        return true;
    }
}
