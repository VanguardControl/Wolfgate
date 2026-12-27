using System.Linq;
using System.Threading.Tasks;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Proteans;
using Content.Shared.Database;
using Content.Shared.Preferences;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Proteans;

/// <summary>What staff can do to the bonded suit a character owns.</summary>
public enum WGBondedSuitStaffAction : byte
{
    Show,
    Give,
    Take,
    Restore,
    Clear,
    Bring,
}

/// <summary>
/// Staff's hand on a purchase, for a character online or not: give, take or restore the suit and its plates, clear its
/// starvations, and put its harness in the world. What staff give is marked as found, so it can't be sold for money; what
/// they restore is as it was.
/// </summary>
public sealed partial class WGBondedSuitSystem
{
    /// <summary>The character a body is played as this round, or the buyer of a harness.</summary>
    internal WGBondedSuitOwner? OwnerOf(EntityUid uid)
    {
        if (TryComp(uid, out WGBondedSuitOwnerComponent? mark))
            return mark.Buyer ?? mark.FreedFrom;

        return _played.Values.FirstOrDefault(played => played.Body == uid)?.Owner;
    }

    /// <summary>A player's character in a slot, or in the one they have selected; null if there is none there.</summary>
    internal async Task<WGBondedSuitOwner?> FindOwner(NetUserId user, int? slot)
    {
        var prefs = await StoredPreferences(user);
        var at = slot ?? prefs?.SelectedCharacterIndex ?? -1;
        return prefs?.Characters.GetValueOrDefault(at) is HumanoidCharacterProfile ? new WGBondedSuitOwner(user, at) : null;
    }

    private async Task<PlayerPreferences?> StoredPreferences(NetUserId user)
    {
        return _preferences.TryGetCachedPreferences(user, out var cached) ? cached : await _db.GetPlayerPreferencesAsync(user, default);
    }

    /// <summary>The plates named in a list, by pattern id or its last word; every plate sold for <c>all</c>. Unknown names are given back.</summary>
    internal List<ProtoId<ModPatternPrototype>> ParsePlates(string names, out List<string> unknown)
    {
        unknown = new List<string>();
        var plates = new List<ProtoId<ModPatternPrototype>>();
        if (!_proto.TryIndex(WGBondedSuitRules.Shop, out var shop))
            return plates;

        foreach (var name in names.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (name.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                plates.AddRange(shop.Plates.Select(offer => offer.Pattern));
                continue;
            }

            var match = shop.Plates.FirstOrDefault(offer => offer.Pattern.Id.Equals(name, StringComparison.OrdinalIgnoreCase)
                                                            || offer.Pattern.Id.Equals("WGPattern" + name, StringComparison.OrdinalIgnoreCase));
            if (match == null)
                unknown.Add(name);
            else
                plates.Add(match.Pattern);
        }

        return plates.Distinct().ToList();
    }

    /// <summary>
    /// Does one thing to a character's suit for a member of staff, and logs it. With no plates named, Give gives the harness
    /// alone and Take takes everything. Gives whether anything changed.
    /// </summary>
    internal async Task<bool> Staff(WGBondedSuitOwner owner,
        WGBondedSuitStaffAction action,
        List<ProtoId<ModPatternPrototype>> plates,
        string admin)
    {
        if (!_proto.TryIndex(WGBondedSuitRules.Shop, out var shop))
            return false;

        var done = action switch
        {
            WGBondedSuitStaffAction.Give => await Write(owner, profile => Given(profile, plates, shop), "wg-bonded-suit-staff-given"),
            WGBondedSuitStaffAction.Take => await Write(owner, profile => Taken(profile, plates, shop), "wg-bonded-suit-staff-taken"),
            WGBondedSuitStaffAction.Restore => await Write(owner, RestoredProfile, "wg-bonded-suit-staff-restored"),
            WGBondedSuitStaffAction.Clear => await Write(owner, Cleared, "wg-bonded-suit-staff-cleared"),
            WGBondedSuitStaffAction.Bring => Bring(owner) != null,
            _ => false,
        };

        var query = AllEntityQuery<WGBondedSuitOwnerComponent, WGProteanBondedHarnessComponent>();
        while (query.MoveNext(out var uid, out var mark, out var harness))
        {
            if (mark.Buyer != owner)
                continue;

            if (action == WGBondedSuitStaffAction.Clear && harness.NeglectCollapses > 0)
            {
                harness.NeglectCollapses = 0;
                Dirty(uid, harness);
                done = true;
            }
            else if (action == WGBondedSuitStaffAction.Take && done && plates.Count == 0)
            {
                // It stays where it is, but it is nobody's: nothing about it is saved.
                mark.Buyer = null;
            }
        }

        if (done)
        {
            _adminLog.Add(LogType.WGProtean, LogImpact.High,
                $"{admin} changed the bonded suit of user {owner.User} slot {owner.Slot}: {action}, plates [{string.Join(", ", plates)}]");
        }

        return done;
    }

    private static HumanoidCharacterProfile? Given(HumanoidCharacterProfile profile,
        List<ProtoId<ModPatternPrototype>> plates,
        WGBondedSuitShopPrototype shop)
    {
        if (!WGBondedSuitRules.CanOwn(profile.Species))
            return null;

        var suit = profile.BondedSuit.Clone();
        if (!suit.Owned)
            suit = new WGBondedSuit { Owned = true, Found = true, Lost = suit.Lost };

        foreach (var plate in plates)
        {
            if (shop.Offer(plate) == null || suit.OwnedPlates.Contains(plate))
                continue;

            suit.OwnedPlates.Add(plate);
            suit.FoundPlates.Add(plate);
        }

        suit = suit.AsOwned();
        return suit.Equals(profile.BondedSuit) ? null : profile.WithBondedSuit(suit);
    }

    private static HumanoidCharacterProfile? Taken(HumanoidCharacterProfile profile,
        List<ProtoId<ModPatternPrototype>> plates,
        WGBondedSuitShopPrototype shop)
    {
        if (!profile.BondedSuit.Owned)
            return null;

        if (plates.Count == 0)
            return profile.WithBondedSuit(WGBondedSuitRules.Lost(profile.BondedSuit));

        var suit = profile.BondedSuit.Clone();
        if (suit.OwnedPlates.RemoveAll(plates.Contains) == 0)
            return null;

        suit.FoundPlates.RemoveAll(plates.Contains);
        suit.Plate = WGBondedSuitRules.StartingPlate(suit.Plate, suit.OwnedPlates, shop);
        return profile.WithBondedSuit(suit.AsOwned());
    }

    private static HumanoidCharacterProfile? RestoredProfile(HumanoidCharacterProfile profile)
    {
        return !profile.BondedSuit.Owned
               && WGBondedSuitRules.CanOwn(profile.Species)
               && WGBondedSuitRules.Restored(profile.BondedSuit) is { } suit
            ? profile.WithBondedSuit(suit)
            : null;
    }

    private static HumanoidCharacterProfile? Cleared(HumanoidCharacterProfile profile)
    {
        if (!profile.BondedSuit.Owned || profile.BondedSuit.Neglect == 0)
            return null;

        var suit = profile.BondedSuit.Clone();
        suit.Neglect = 0;
        return profile.WithBondedSuit(suit);
    }

    /// <summary>
    /// Gives a character in the round their harness, fitted out as at a spawn, on their back or in their hands. Not if one of
    /// theirs is still about.
    /// </summary>
    internal EntityUid? Bring(WGBondedSuitOwner owner)
    {
        if (!_played.TryGetValue(owner.User, out var played)
            || played.Owner != owner
            || TerminatingOrDeleted(played.Body)
            || Outstanding(owner) != null
            || !_proto.TryIndex(WGBondedSuitRules.Shop, out var shop)
            || _preferences.GetPreferencesOrNull(owner.User)?.Characters.GetValueOrDefault(owner.Slot) is not HumanoidCharacterProfile profile
            || !profile.BondedSuit.Owned)
            return null;

        var harness = SpawnAtPosition(shop.Harness, Transform(played.Body).Coordinates);
        Outfit(harness, owner, profile, played.Job);
        if (!_inventory.TryEquip(played.Body, harness, BackSlot, silent: true))
            _hands.PickupOrDrop(played.Body, harness, checkActionBlocker: false);
        return harness;
    }

    /// <summary>Makes a harness its Protean was stapled back into its buyer's again, and gives them the purchase back.</summary>
    internal void StapledBack(EntityUid harness, WGBondedSuitOwner owner)
    {
        var mark = EnsureComp<WGBondedSuitOwnerComponent>(harness);
        mark.Buyer = owner;
        _bonded.SetSerial(harness, owner.Serial);
        _ = Write(owner, RestoredProfile, "wg-bonded-suit-staff-restored");
    }

    /// <summary>One line on what a character owns, or last lost; null if there is no such character.</summary>
    internal async Task<string?> Describe(WGBondedSuitOwner owner)
    {
        if ((await StoredPreferences(owner.User))?.Characters.GetValueOrDefault(owner.Slot) is not HumanoidCharacterProfile profile)
            return null;

        var suit = profile.BondedSuit;
        if (!suit.Owned)
        {
            return WGBondedSuitRules.Restored(suit) is { } lost
                ? Loc.GetString("wg-bonded-suit-staff-show-lost", ("name", profile.Name), ("slot", owner.Slot), ("plates", Listed(lost.OwnedPlates)))
                : Loc.GetString("wg-bonded-suit-staff-show-none", ("name", profile.Name), ("slot", owner.Slot));
        }

        return Loc.GetString("wg-bonded-suit-staff-show",
            ("name", profile.Name),
            ("slot", owner.Slot),
            ("found", suit.Found ? "yes" : "no"),
            ("plates", Listed(suit.OwnedPlates)),
            ("foundPlates", Listed(suit.FoundPlates)),
            ("modules", suit.Modules.Count == 0 ? "-" : string.Join(", ", suit.Modules)),
            ("neglect", suit.Neglect),
            ("harness", Outstanding(owner) is { } about ? ToPrettyString(about).ToString() : "-"));
    }

    private static string Listed(List<ProtoId<ModPatternPrototype>> plates)
    {
        return plates.Count == 0 ? "-" : string.Join(", ", plates);
    }
}
