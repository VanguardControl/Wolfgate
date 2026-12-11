using System.Collections.Generic;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Proteans;
using NUnit.Framework;
using Robust.Shared.Prototypes;

namespace Content.Tests._WG.Proteans;

/// <summary>
/// Settling a kept suit buys the harness and plates once from the balance, drops what it can't cover, sells back what
/// is no longer asked for at the refund share, never takes ownership from the client, and the bill matches.
/// </summary>
[TestFixture]
[TestOf(typeof(WGKeptSuitRules))]
public sealed class KeptSuitSettleTest
{
    private static readonly ProtoId<ModPatternPrototype> Engineer = "WGPatternEngineer";
    private static readonly ProtoId<ModPatternPrototype> Volta = "WGPatternVolta";
    private static readonly ProtoId<ModPatternPrototype> Zastavnik = "WGPatternZastavnik";

    private static WGKeptSuitShopPrototype Shop()
    {
        return new WGKeptSuitShopPrototype
        {
            Price = 800000,
            Plates = new List<WGKeptPlateOffer>
            {
                new() { Pattern = Engineer, Price = 150000 },
                new() { Pattern = Volta, Price = 400000, Faction = "wg-kept-suit-faction-tsf" },
            },
        };
    }

    private static WGKeptSuit Want(params ProtoId<ModPatternPrototype>[] plates)
    {
        return new WGKeptSuit { Wanted = true, Plates = new List<ProtoId<ModPatternPrototype>>(plates) };
    }

    [Test]
    public void BuysOnceAndKeepsWhatItOwns()
    {
        var shop = Shop();
        var sent = Want(Engineer);
        sent.Plate = Engineer;

        Assert.That(WGKeptSuitRules.Bill(sent, shop), Is.EqualTo((950000, 0)));
        var bought = WGKeptSuitRules.Settle(sent, null, 1000000, shop);
        Assert.Multiple(() =>
        {
            Assert.That(bought.Balance, Is.EqualTo(50000));
            Assert.That(bought.Spent, Is.EqualTo(950000));
            Assert.That(bought.Suit.Owned);
            Assert.That(bought.Suit.OwnedPlates, Is.EqualTo(new[] { Engineer }));
            Assert.That(bought.Suit.Plate, Is.EqualTo(Engineer));
            Assert.That(bought.Changed);
        });

        // Saving the settled copy again buys nothing.
        var again = WGKeptSuitRules.Settle(bought.Suit, bought.Suit, bought.Balance, shop);
        Assert.Multiple(() =>
        {
            Assert.That(again.Balance, Is.EqualTo(50000));
            Assert.That(again.Changed, Is.False);
            Assert.That(WGKeptSuitRules.Bill(bought.Suit, shop), Is.EqualTo((0, 0)));
        });
    }

    [Test]
    public void DropsWhatItCantCover()
    {
        var shop = Shop();
        var poor = WGKeptSuitRules.Settle(Want(Engineer), null, 700000, shop);
        Assert.Multiple(() =>
        {
            Assert.That(poor.Suit.Owned, Is.False, "the harness costs more than the balance");
            Assert.That(poor.Suit.Wanted, Is.False);
            Assert.That(poor.Suit.Plates, Is.Empty, "no plates without the harness");
            Assert.That(poor.Balance, Is.EqualTo(700000));
            Assert.That(poor.Changed);
        });

        var some = WGKeptSuitRules.Settle(Want(Engineer, Volta), null, 1000000, shop);
        Assert.Multiple(() =>
        {
            Assert.That(some.Suit.Owned);
            Assert.That(some.Suit.OwnedPlates, Is.EqualTo(new[] { Engineer }), "the faction plate didn't fit the balance");
            Assert.That(some.Balance, Is.EqualTo(50000));
        });
    }

    [Test]
    public void ClientCantGrantItself()
    {
        var shop = Shop();
        var forged = Want(Engineer);
        forged.Owned = true;
        forged.OwnedPlates = new List<ProtoId<ModPatternPrototype>> { Engineer, Volta };
        forged.Modules = new List<EntProtoId> { "ModsuitModuleJetpack" };
        forged.Neglect = 0;

        var stored = new WGKeptSuit { Owned = true, Neglect = 2, Modules = new List<EntProtoId> { "ModsuitModuleGps" } }.AsOwned();
        var settled = WGKeptSuitRules.Settle(forged, stored, 100000, shop);
        Assert.Multiple(() =>
        {
            Assert.That(settled.Suit.OwnedPlates, Is.Empty, "the client said it owned plates it never bought");
            Assert.That(settled.Suit.Modules, Is.EqualTo(new EntProtoId[] { "ModsuitModuleGps" }), "modules come from the stored copy");
            Assert.That(settled.Suit.Neglect, Is.EqualTo(2), "neglect comes from the stored copy");
            Assert.That(settled.Balance, Is.EqualTo(100000), "the engineer plate was too dear and is dropped");
        });
    }

    [Test]
    public void SellsBack()
    {
        var shop = Shop();
        var stored = new WGKeptSuit
        {
            Owned = true,
            OwnedPlates = new List<ProtoId<ModPatternPrototype>> { Engineer, Volta },
            Plate = Engineer,
            Modules = new List<EntProtoId> { "ModsuitModuleGps" },
            Neglect = 1,
        }.AsOwned();

        var lessPlate = stored.Clone();
        lessPlate.Plates.Remove(Engineer);
        Assert.That(WGKeptSuitRules.Bill(lessPlate, shop), Is.EqualTo((0, 75000)));
        var plate = WGKeptSuitRules.Settle(lessPlate, stored, 0, shop);
        Assert.Multiple(() =>
        {
            Assert.That(plate.Balance, Is.EqualTo(75000));
            Assert.That(plate.Suit.OwnedPlates, Is.EqualTo(new[] { Volta }));
            Assert.That(plate.Suit.Plate, Is.Null, "the starting plate went with it");
            Assert.That(plate.Suit.Modules, Has.Count.EqualTo(1));
        });

        var none = stored.Clone();
        none.Wanted = false;
        none.Plates.Clear();
        Assert.That(WGKeptSuitRules.Bill(none, shop), Is.EqualTo((0, 400000 + 75000 + 200000)));
        var sold = WGKeptSuitRules.Settle(none, stored, 0, shop);
        Assert.Multiple(() =>
        {
            Assert.That(sold.Balance, Is.EqualTo(675000));
            Assert.That(sold.Suit.Owned, Is.False);
            Assert.That(sold.Suit.OwnedPlates, Is.Empty);
            Assert.That(sold.Suit.Modules, Is.Empty);
            Assert.That(sold.Suit.Neglect, Is.Zero);
        });
    }

    [Test]
    public void StartingPlateIsCivilianAndOwned()
    {
        var shop = Shop();
        var owned = new List<ProtoId<ModPatternPrototype>> { Engineer, Volta };
        Assert.Multiple(() =>
        {
            Assert.That(WGKeptSuitRules.StartingPlate(Engineer, owned, shop), Is.EqualTo(Engineer));
            Assert.That(WGKeptSuitRules.StartingPlate(Volta, owned, shop), Is.Null, "a faction plate is never the default");
            Assert.That(WGKeptSuitRules.StartingPlate(Zastavnik, owned, shop), Is.Null, "a plate not owned");
            Assert.That(WGKeptSuitRules.StartingPlate(shop.Standard, owned, shop), Is.Null, "Standard is stored as none");
        });
    }

    [Test]
    public void StoredColumns()
    {
        var ids = new List<ProtoId<ModPatternPrototype>> { Engineer, Volta };
        var stored = WGKeptSuitRules.ToStored(ids);
        Assert.Multiple(() =>
        {
            Assert.That(stored, Is.EqualTo("WGPatternEngineer,WGPatternVolta"));
            Assert.That(WGKeptSuitRules.FromStored(stored), Is.EqualTo(new[] { "WGPatternEngineer", "WGPatternVolta" }));
            Assert.That(WGKeptSuitRules.FromStored(""), Is.Empty);
            Assert.That(WGKeptSuitRules.FromStored(null), Is.Empty);
        });
    }
}
