using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Modsuits;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Proteans;

/// <summary>What settling a kept suit left: the suit, the balance, and what was bought and sold.</summary>
public readonly record struct WGKeptSuitSettlement(WGKeptSuit Suit, int Balance, int Spent, int Refunded, bool Changed);

/// <summary>Validation, prices and settling for the kept suit a character buys in the creator.</summary>
public static class WGKeptSuitRules
{
    /// <summary>The one shop the creator and the server price from.</summary>
    public static readonly ProtoId<WGKeptSuitShopPrototype> Shop = "WGKeptSuitShop";

    /// <summary>Most modules saved with a suit; far more than any theme fits.</summary>
    public const int MaxModules = 32;

    /// <summary>What an owned suit or plate taken off in the creator pays back.</summary>
    public static int Refund(int price) => price * WGAugmentRules.RefundPercent / 100;

    /// <summary>Whether a species can own one: Proteans grow their own.</summary>
    public static bool CanOwn(ProtoId<SpeciesPrototype> species) => species != WGProteanSystem.Species;

    /// <summary>
    /// The suit with what no version sells dropped, its picks cleared for a species that can't own one, and its
    /// starting plate one it asks for that isn't a faction plate. The owned state is only cleaned, never granted.
    /// </summary>
    public static WGKeptSuit Validate(WGKeptSuit? suit, ProtoId<SpeciesPrototype> species, IPrototypeManager proto)
    {
        var valid = suit?.Clone() ?? new WGKeptSuit();
        // Crafted network data can deliver null lists.
        valid.Plates ??= new();
        valid.OwnedPlates ??= new();
        valid.Modules ??= new();

        proto.TryIndex(Shop, out var shop);
        bool Sold(ProtoId<ModPatternPrototype> plate) => shop?.Offer(plate) != null;

        valid.Plates = valid.Plates.Where(Sold).Distinct().ToList();
        valid.OwnedPlates = valid.Owned ? valid.OwnedPlates.Where(Sold).Distinct().ToList() : new();
        valid.Modules = valid.Owned
            ? valid.Modules.Where(m => proto.HasIndex<EntityPrototype>(m)).Take(MaxModules).ToList()
            : new();
        valid.Neglect = Math.Max(valid.Neglect, 0);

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
        WGKeptSuitShopPrototype? shop)
    {
        if (plate is not { } picked || shop == null || picked == shop.Standard || !plates.Contains(picked))
            return null;

        return shop.Offer(picked) is { Faction: null } ? picked : (ProtoId<ModPatternPrototype>?) null;
    }

    /// <summary>
    /// Settles a suit a client saved against the stored one. Plates and the suit no longer asked for are sold back
    /// first; then the suit, and each plate asked for, is bought from the balance if it covers it, else dropped. The
    /// owned state, modules and neglect come from <paramref name="stored"/>, never the client.
    /// </summary>
    public static WGKeptSuitSettlement Settle(WGKeptSuit sent,
        WGKeptSuit? stored,
        int balance,
        WGKeptSuitShopPrototype shop)
    {
        var owned = stored?.Owned ?? false;
        var plates = owned ? stored!.OwnedPlates.Where(p => shop.Offer(p) != null).Distinct().ToList() : new List<ProtoId<ModPatternPrototype>>();
        var modules = owned ? new List<EntProtoId>(stored!.Modules) : new List<EntProtoId>();
        var neglect = owned ? stored!.Neglect : 0;
        var spent = 0;
        var refunded = 0;
        var changed = false;

        if (owned && !sent.Wanted)
        {
            refunded += Refund(shop.Price) + plates.Sum(p => Refund(shop.Offer(p)!.Price));
            owned = false;
            plates.Clear();
            modules.Clear();
            neglect = 0;
            changed = true;
        }
        else if (owned)
        {
            foreach (var plate in plates.Where(p => !sent.Plates.Contains(p)).ToList())
            {
                refunded += Refund(shop.Offer(plate)!.Price);
                plates.Remove(plate);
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

        var suit = new WGKeptSuit
        {
            Wanted = owned,
            Plates = new List<ProtoId<ModPatternPrototype>>(plates),
            Plate = owned ? StartingPlate(sent.Plate, plates, shop) : null,
            Owned = owned,
            OwnedPlates = plates,
            Modules = modules,
            Neglect = neglect,
        };

        return new WGKeptSuitSettlement(suit, balance, spent, refunded, changed || !suit.Equals(sent));
    }

    /// <summary>What saving a suit as it is would cost and pay back, as the creator's bill shows it.</summary>
    public static (int Due, int Refund) Bill(WGKeptSuit suit, WGKeptSuitShopPrototype shop)
    {
        int PlateRefund(ProtoId<ModPatternPrototype> plate) => shop.Offer(plate) is { } offer ? Refund(offer.Price) : 0;

        if (!suit.Wanted)
            return (0, suit.Owned ? Refund(shop.Price) + suit.OwnedPlates.Sum(PlateRefund) : 0);

        var due = suit.Owned ? 0 : shop.Price;
        var owned = suit.Owned ? suit.OwnedPlates : new List<ProtoId<ModPatternPrototype>>();
        due += suit.Plates.Where(p => !owned.Contains(p)).Sum(p => shop.Offer(p)?.Price ?? 0);
        return (due, owned.Where(p => !suit.Plates.Contains(p)).Sum(PlateRefund));
    }

    /// <summary>Whether an owned suit has a plate: Standard, or one bought for it.</summary>
    public static bool Owns(WGKeptSuit suit, ProtoId<ModPatternPrototype> plate, WGKeptSuitShopPrototype shop)
    {
        return suit.Owned && (plate == shop.Standard || suit.OwnedPlates.Contains(plate));
    }

    /// <summary>The suit with nothing owned, as a lapse, a freeing or a theft leaves it.</summary>
    public static WGKeptSuit Lost()
    {
        return new WGKeptSuit();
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
