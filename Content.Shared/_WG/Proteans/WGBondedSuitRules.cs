using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Modsuits;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Proteans;

/// <summary>What settling a bonded suit left: the suit, the balance, and what was bought and sold.</summary>
public readonly record struct WGBondedSuitSettlement(WGBondedSuit Suit, int Balance, int Spent, int Refunded, bool Changed);

/// <summary>
/// What confirming a profile in the creator costs and pays back on both its paid tabs, which one save settles.
/// </summary>
public readonly record struct WGCreatorBill(int AugmentDue, int AugmentRefund, int SuitDue, int SuitRefund)
{
    /// <summary>What the Augments tab's picks come to, less than zero when they pay back.</summary>
    public int AugmentNet => AugmentDue - AugmentRefund;

    /// <summary>What the Bonded suit tab's picks come to, less than zero when they pay back.</summary>
    public int SuitNet => SuitDue - SuitRefund;

    public int Net => AugmentNet + SuitNet;

    /// <summary>
    /// Whether the server would buy all of it. Augments settle first, so a suit sold in the same save can't pay for them.
    /// </summary>
    public bool Covered(int balance) => AugmentNet <= balance && Net <= balance;
}

/// <summary>Validation, prices and settling for the bonded suit a character buys in the creator.</summary>
public static class WGBondedSuitRules
{
    /// <summary>The one shop the creator and the server price from.</summary>
    public static readonly ProtoId<WGBondedSuitShopPrototype> Shop = "WGBondedSuitShop";

    /// <summary>Most modules saved with a suit; far more than any theme fits.</summary>
    public const int MaxModules = 32;

    /// <summary>
    /// What a paid-for price pays back when it is taken off in the creator: the augments' refund share, less an equal part
    /// for each starvation, which leaves nothing at the count that would lapse the purchase.
    /// </summary>
    public static int Refund(int price, int neglect, WGBondedSuitShopPrototype shop)
    {
        var full = price * WGAugmentRules.RefundPercent / 100;
        var limit = Math.Max(shop.NeglectLapse, 1);
        return (int) ((long) full * (limit - Math.Clamp(neglect, 0, limit)) / limit);
    }

    /// <summary>What an owned plate pays back; nothing if it was found.</summary>
    public static int PlateRefund(WGBondedSuit owned, ProtoId<ModPatternPrototype> plate, WGBondedSuitShopPrototype shop)
    {
        return shop.Offer(plate) is { } offer && !owned.FoundPlates.Contains(plate) ? Refund(offer.Price, owned.Neglect, shop) : 0;
    }

    /// <summary>What an owned suit pays back with every plate it has; a found harness adds nothing.</summary>
    public static int SuitRefund(WGBondedSuit owned, WGBondedSuitShopPrototype shop)
    {
        return (owned.Found ? 0 : Refund(shop.Price, owned.Neglect, shop)) + owned.OwnedPlates.Sum(plate => PlateRefund(owned, plate, shop));
    }

    /// <summary>Whether a species can own one: Proteans grow their own.</summary>
    public static bool CanOwn(ProtoId<SpeciesPrototype> species) => species != WGProteanSystem.Species;

    /// <summary>
    /// The suit with what no version sells dropped, its picks cleared for a species that can't own one, and its
    /// starting plate one it asks for that isn't a faction plate. The owned state is only cleaned, never granted.
    /// </summary>
    public static WGBondedSuit Validate(WGBondedSuit? suit, ProtoId<SpeciesPrototype> species, IPrototypeManager proto)
    {
        var valid = suit?.Clone() ?? new WGBondedSuit();
        // Crafted network data can deliver null lists.
        valid.Plates ??= new();
        valid.OwnedPlates ??= new();
        valid.Modules ??= new();
        valid.FoundPlates ??= new();
        valid.Lost ??= "";

        proto.TryIndex(Shop, out var shop);
        bool Sold(ProtoId<ModPatternPrototype> plate) => shop?.Offer(plate) != null;

        valid.Plates = valid.Plates.Where(Sold).Distinct().ToList();
        valid.OwnedPlates = valid.Owned ? valid.OwnedPlates.Where(Sold).Distinct().ToList() : new();
        valid.Modules = valid.Owned
            ? valid.Modules.Where(m => proto.HasIndex<EntityPrototype>(m)).Take(MaxModules).ToList()
            : new();
        valid.Neglect = Math.Max(valid.Neglect, 0);
        valid.Found &= valid.Owned;
        valid.FoundPlates = valid.FoundPlates.Where(valid.OwnedPlates.Contains).Distinct().ToList();

        if (!valid.Wanted || !CanOwn(species))
        {
            valid.Wanted = false;
            valid.Plates.Clear();
        }

        valid.Plate = StartingPlate(valid.Plate, valid.Plates, shop);
        return valid;
    }

    /// <summary>The plate asked for if it is a civilian one among <paramref name="plates"/>; else null, for Standard.</summary>
    public static ProtoId<ModPatternPrototype>? StartingPlate(ProtoId<ModPatternPrototype>? plate,
        IReadOnlyCollection<ProtoId<ModPatternPrototype>> plates,
        WGBondedSuitShopPrototype? shop)
    {
        if (plate is not { } picked || shop == null || picked == shop.Standard || !plates.Contains(picked))
            return null;

        return shop.Offer(picked) is { Faction: null } ? picked : (ProtoId<ModPatternPrototype>?) null;
    }

    /// <summary>
    /// Settles a suit a client saved against the stored one. Plates and the suit no longer asked for are sold back
    /// first; then the suit, and each plate asked for, is bought from the balance if it covers it, else dropped. The
    /// owned state, modules, neglect and what was found come from <paramref name="stored"/>, never the client. While the
    /// character is <paramref name="inRound"/> nothing is sold: it keeps all it owns, and may still buy.
    /// </summary>
    public static WGBondedSuitSettlement Settle(WGBondedSuit sent,
        WGBondedSuit? stored,
        int balance,
        WGBondedSuitShopPrototype shop,
        bool inRound = false)
    {
        var asked = sent;
        if (inRound && stored != null)
            sent = Unsold(sent, stored);

        var owned = stored?.Owned ?? false;
        var plates = owned ? stored!.OwnedPlates.Where(p => shop.Offer(p) != null).Distinct().ToList() : new List<ProtoId<ModPatternPrototype>>();
        var modules = owned ? new List<EntProtoId>(stored!.Modules) : new List<EntProtoId>();
        var neglect = owned ? stored!.Neglect : 0;
        var found = owned && stored!.Found;
        var foundPlates = plates.Where(p => stored!.FoundPlates.Contains(p)).ToList();
        var spent = 0;
        var refunded = 0;
        var changed = false;

        if (owned && !sent.Wanted)
        {
            refunded += SuitRefund(stored!, shop);
            owned = false;
            plates.Clear();
            modules.Clear();
            foundPlates.Clear();
            neglect = 0;
            found = false;
            changed = true;
        }
        else if (owned)
        {
            foreach (var plate in plates.Where(p => !sent.Plates.Contains(p)).ToList())
            {
                refunded += PlateRefund(stored!, plate, shop);
                plates.Remove(plate);
                foundPlates.Remove(plate);
                changed = true;
            }
        }

        balance += refunded;

        if (sent.Wanted && !owned)
        {
            changed = true;
            if (balance >= shop.Price)
            {
                balance -= shop.Price;
                spent += shop.Price;
                owned = true;
            }
        }

        if (owned && sent.Wanted)
        {
            foreach (var plate in sent.Plates.Distinct())
            {
                if (plates.Contains(plate) || shop.Offer(plate) is not { } offer)
                    continue;

                changed = true;
                if (balance < offer.Price)
                    continue;

                balance -= offer.Price;
                spent += offer.Price;
                plates.Add(plate);
            }
        }

        var suit = new WGBondedSuit
        {
            Wanted = owned,
            Plates = new List<ProtoId<ModPatternPrototype>>(plates),
            Plate = owned ? StartingPlate(sent.Plate, plates, shop) : null,
            Owned = owned,
            OwnedPlates = plates,
            Modules = modules,
            Neglect = neglect,
            Found = found,
            FoundPlates = foundPlates,
            Lost = stored?.Lost ?? "",
        };

        return new WGBondedSuitSettlement(suit, balance, spent, refunded, changed || !suit.Equals(asked));
    }

    /// <summary>The suit asking again for everything in <paramref name="owned"/>, so settling it sells nothing.</summary>
    public static WGBondedSuit Unsold(WGBondedSuit suit, WGBondedSuit owned)
    {
        if (!owned.Owned)
            return suit;

        var unsold = suit.Clone();
        unsold.Plates = suit.Wanted ? owned.OwnedPlates.Union(suit.Plates).ToList() : owned.OwnedPlates.ToList();
        unsold.Wanted = true;
        return unsold;
    }

    /// <summary>What saving a suit as it is would cost and pay back, as the creator's bill shows it.</summary>
    public static (int Due, int Refund) Bill(WGBondedSuit suit, WGBondedSuitShopPrototype shop)
    {
        if (!suit.Wanted)
            return (0, suit.Owned ? SuitRefund(suit, shop) : 0);

        var due = suit.Owned ? 0 : shop.Price;
        var owned = suit.Owned ? suit.OwnedPlates : new List<ProtoId<ModPatternPrototype>>();
        due += suit.Plates.Where(p => !owned.Contains(p)).Sum(p => shop.Offer(p)?.Price ?? 0);
        return (due, owned.Where(p => !suit.Plates.Contains(p)).Sum(p => PlateRefund(suit, p, shop)));
    }

    /// <summary>
    /// What saving a profile would cost and pay back on both paid tabs. A species that can't own a suit sells it.
    /// </summary>
    public static WGCreatorBill CreatorBill(HumanoidCharacterProfile profile, IPrototypeManager proto, bool inRound)
    {
        var augmentRefund = WGAugmentRules.Sold(profile, proto).Sum(sold => sold.Refund);
        var bill = new WGCreatorBill(WGAugmentRules.Due(profile, proto), augmentRefund, 0, 0);
        if (!proto.TryIndex(Shop, out var shop))
            return bill;

        var suit = profile.BondedSuit;
        if (!CanOwn(profile.Species))
        {
            suit = suit.Clone();
            suit.Wanted = false;
        }

        var (due, refund) = Bill(inRound ? Unsold(suit, suit) : suit, shop);
        return bill with { SuitDue = due, SuitRefund = refund };
    }

    /// <summary>
    /// The plates a character could bring its suit in on a role, in the shop's order: those of the bonded loadouts the
    /// role lists that the character may pick, where one without a plate of its own brings Standard or a civilian one.
    /// </summary>
    public static List<ProtoId<ModPatternPrototype>> RolePlates(HumanoidCharacterProfile profile,
        ProtoId<RoleLoadoutPrototype> role,
        ICommonSession? session,
        WGBondedSuitShopPrototype shop,
        IDependencyCollection collection)
    {
        var plates = new List<ProtoId<ModPatternPrototype>>();
        var proto = collection.Resolve<IPrototypeManager>();
        if (!proto.TryIndex(role, out var roleProto))
            return plates;

        var loadout = new RoleLoadout(role);
        var civilian = false;
        var faction = new HashSet<ProtoId<ModPatternPrototype>>();
        foreach (var id in Listed(roleProto, proto))
        {
            if (!proto.TryIndex(id, out var entry)
                || entry.Effects.OfType<WGOwnsBondedSuitLoadoutEffect>().FirstOrDefault() is not { } effect
                || !loadout.IsValid(profile, session, id, collection, out _))
                continue;

            if (effect.Plate is { } plate)
                faction.Add(plate);
            else
                civilian = true;
        }

        if (civilian)
            plates.Add(shop.Standard);
        plates.AddRange(shop.Plates
            .Where(offer => offer.Faction == null ? civilian : faction.Contains(offer.Pattern))
            .Select(offer => offer.Pattern));
        return plates.Where(plate => Owns(profile.BondedSuit, plate, shop)).ToList();
    }

    /// <summary>Every loadout a role's groups list, with the groups' one level of subgroups.</summary>
    public static IEnumerable<ProtoId<LoadoutPrototype>> Listed(RoleLoadoutPrototype role, IPrototypeManager proto)
    {
        foreach (var groupId in role.Groups)
        {
            if (!proto.TryIndex(groupId, out var group))
                continue;

            foreach (var id in group.Loadouts)
            {
                yield return id;
            }

            foreach (var subId in group.Subgroups)
            {
                if (!proto.TryIndex(subId, out var sub))
                    continue;

                foreach (var id in sub.Loadouts)
                {
                    yield return id;
                }
            }
        }
    }

    /// <summary>Whether an owned suit has a plate: Standard, or one bought for it.</summary>
    public static bool Owns(WGBondedSuit suit, ProtoId<ModPatternPrototype> plate, WGBondedSuitShopPrototype shop)
    {
        return suit.Owned && (plate == shop.Standard || suit.OwnedPlates.Contains(plate));
    }

    /// <summary>
    /// Nothing owned, as a lapse, a freeing or a theft leaves a character, with a note of what it had for
    /// <see cref="Restored"/>. Its modules aren't noted: they went with the harness.
    /// </summary>
    public static WGBondedSuit Lost(WGBondedSuit suit)
    {
        return new WGBondedSuit
        {
            Lost = string.Join(";", new[] { suit.Found ? "1" : "0", suit.Plate?.Id ?? "", ToStored(suit.OwnedPlates), ToStored(suit.FoundPlates) }),
        };
    }

    /// <summary>The suit a character last lost, owned again with its plates and no starvations; null if it lost none.</summary>
    public static WGBondedSuit? Restored(WGBondedSuit suit)
    {
        var parts = suit.Lost.Split(';', StringSplitOptions.None);
        if (parts.Length != 4)
            return null;

        return new WGBondedSuit
        {
            Owned = true,
            Found = parts[0] == "1",
            Plate = parts[1].Length == 0 ? (ProtoId<ModPatternPrototype>?) null : new ProtoId<ModPatternPrototype>(parts[1]),
            OwnedPlates = FromStored(parts[2]).Select(p => new ProtoId<ModPatternPrototype>(p)).ToList(),
            FoundPlates = FromStored(parts[3]).Select(p => new ProtoId<ModPatternPrototype>(p)).ToList(),
        }.AsOwned();
    }

    /// <summary>The saved modules that are still in the harness, counting copies: a list only its removals change.</summary>
    public static List<EntProtoId> StillIn(IEnumerable<EntProtoId> saved, IEnumerable<EntProtoId> inside)
    {
        var left = inside.ToList();
        return saved.Where(left.Remove).ToList();
    }

    /// <summary>Ids as one stored column, comma-separated; empty for none.</summary>
    public static string ToStored<T>(IEnumerable<T> ids)
    {
        return string.Join(',', ids.Select(id => id?.ToString()).Where(id => !string.IsNullOrEmpty(id)));
    }

    /// <summary>The ids in a stored column.</summary>
    public static List<string> FromStored(string? stored)
    {
        return string.IsNullOrWhiteSpace(stored)
            ? new List<string>()
            : stored.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }
}
