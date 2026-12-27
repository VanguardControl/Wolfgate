using System;
using System.Collections.Generic;
using Content.Server._WG.Proteans;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Proteans;
using NUnit.Framework;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Tests._WG.Proteans;

/// <summary>
/// Settling a bonded suit buys the harness and plates once from the balance, drops what it can't cover, sells back what
/// is no longer asked for at the refund share less a third for each starvation, pays nothing for what was found, never takes ownership from the client, sells nothing while the character
/// is in the round, and the bill matches. A buyer's serial is always the same.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBondedSuitRules))]
public sealed class BondedSuitSettleTest
{
    private static readonly ProtoId<ModPatternPrototype> Engineer = "WGPatternEngineer";
    private static readonly ProtoId<ModPatternPrototype> Volta = "WGPatternVolta";
    private static readonly ProtoId<ModPatternPrototype> Zastavnik = "WGPatternZastavnik";

    private static WGBondedSuitShopPrototype Shop()
    {
        return new WGBondedSuitShopPrototype
        {
            Price = 800000,
            Plates = new List<WGBondedPlateOffer>
            {
                new() { Pattern = Engineer, Price = 150000 },
                new() { Pattern = Volta, Price = 400000, Faction = "wg-bonded-suit-faction-tsf" },
            },
        };
    }

    private static WGBondedSuit Want(params ProtoId<ModPatternPrototype>[] plates)
    {
        return new WGBondedSuit { Wanted = true, Plates = new List<ProtoId<ModPatternPrototype>>(plates) };
    }

    [Test]
    public void BuysOnceAndKeepsWhatItOwns()
    {
        var shop = Shop();
        var sent = Want(Engineer);
        sent.Plate = Engineer;

        Assert.That(WGBondedSuitRules.Bill(sent, shop), Is.EqualTo((950000, 0)));
        var bought = WGBondedSuitRules.Settle(sent, null, 1000000, shop);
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
        var again = WGBondedSuitRules.Settle(bought.Suit, bought.Suit, bought.Balance, shop);
        Assert.Multiple(() =>
        {
            Assert.That(again.Balance, Is.EqualTo(50000));
            Assert.That(again.Changed, Is.False);
            Assert.That(WGBondedSuitRules.Bill(bought.Suit, shop), Is.EqualTo((0, 0)));
        });
    }

    [Test]
    public void DropsWhatItCantCover()
    {
        var shop = Shop();
        var poor = WGBondedSuitRules.Settle(Want(Engineer), null, 700000, shop);
        Assert.Multiple(() =>
        {
            Assert.That(poor.Suit.Owned, Is.False, "the harness costs more than the balance");
            Assert.That(poor.Suit.Wanted, Is.False);
            Assert.That(poor.Suit.Plates, Is.Empty, "no plates without the harness");
            Assert.That(poor.Balance, Is.EqualTo(700000));
            Assert.That(poor.Changed);
        });

        var some = WGBondedSuitRules.Settle(Want(Engineer, Volta), null, 1000000, shop);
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

        var stored = new WGBondedSuit { Owned = true, Neglect = 2, Modules = new List<EntProtoId> { "ModsuitModuleGps" } }.AsOwned();
        var settled = WGBondedSuitRules.Settle(forged, stored, 100000, shop);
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
        var stored = new WGBondedSuit
        {
            Owned = true,
            OwnedPlates = new List<ProtoId<ModPatternPrototype>> { Engineer, Volta },
            Plate = Engineer,
            Modules = new List<EntProtoId> { "ModsuitModuleGps" },
            Neglect = 1,
        }.AsOwned();

        var lessPlate = stored.Clone();
        lessPlate.Plates.Remove(Engineer);
        Assert.That(WGBondedSuitRules.Bill(lessPlate, shop), Is.EqualTo((0, 50000)), "half its price, less a third for the starvation");
        var plate = WGBondedSuitRules.Settle(lessPlate, stored, 0, shop);
        Assert.Multiple(() =>
        {
            Assert.That(plate.Balance, Is.EqualTo(50000));
            Assert.That(plate.Suit.OwnedPlates, Is.EqualTo(new[] { Volta }));
            Assert.That(plate.Suit.Plate, Is.Null, "the starting plate went with it");
            Assert.That(plate.Suit.Modules, Has.Count.EqualTo(1));
        });

        var none = stored.Clone();
        none.Wanted = false;
        none.Plates.Clear();
        Assert.That(WGBondedSuitRules.Bill(none, shop), Is.EqualTo((0, 266666 + 50000 + 133333)));
        var sold = WGBondedSuitRules.Settle(none, stored, 0, shop);
        Assert.Multiple(() =>
        {
            Assert.That(sold.Balance, Is.EqualTo(449999));
            Assert.That(sold.Suit.Owned, Is.False);
            Assert.That(sold.Suit.OwnedPlates, Is.Empty);
            Assert.That(sold.Suit.Modules, Is.Empty);
            Assert.That(sold.Suit.Neglect, Is.Zero);
        });
    }

    /// <summary>Starved twice of three, selling and buying back to start the count over costs nearly the whole suit.</summary>
    [Test]
    public void StarvationsCutTheRefund()
    {
        var shop = Shop();
        Assert.Multiple(() =>
        {
            Assert.That(WGBondedSuitRules.Refund(900000, 0, shop), Is.EqualTo(450000));
            Assert.That(WGBondedSuitRules.Refund(900000, 1, shop), Is.EqualTo(300000));
            Assert.That(WGBondedSuitRules.Refund(900000, 2, shop), Is.EqualTo(150000));
            Assert.That(WGBondedSuitRules.Refund(900000, 7, shop), Is.Zero, "never below nothing");
        });
    }

    /// <summary>A found suit sells for nothing, but a plate bought for it later still pays; the client can't claim otherwise.</summary>
    [Test]
    public void FoundSellsForNothing()
    {
        var shop = Shop();
        var stored = new WGBondedSuit
        {
            Owned = true,
            Found = true,
            OwnedPlates = new List<ProtoId<ModPatternPrototype>> { Engineer },
            FoundPlates = new List<ProtoId<ModPatternPrototype>> { Engineer },
        }.AsOwned();

        var asking = stored.Clone();
        asking.Plates.Add(Volta);
        var bought = WGBondedSuitRules.Settle(asking, stored, 400000, shop);
        Assert.Multiple(() =>
        {
            Assert.That(bought.Balance, Is.Zero);
            Assert.That(bought.Suit.Found, "buying a plate doesn't pay for the harness");
            Assert.That(bought.Suit.FoundPlates, Is.EqualTo(new[] { Engineer }));
        });

        var none = new WGBondedSuit();
        var billed = bought.Suit.Clone();
        billed.Wanted = false;
        Assert.That(WGBondedSuitRules.Bill(billed, shop), Is.EqualTo((0, 200000)), "the creator should show the same");
        var sold = WGBondedSuitRules.Settle(none, bought.Suit, 0, shop);
        Assert.Multiple(() =>
        {
            Assert.That(sold.Balance, Is.EqualTo(200000), "only the plate was paid for");
            Assert.That(sold.Suit.Owned, Is.False);
            Assert.That(sold.Suit.Found, Is.False, "one bought next is paid for");
        });
    }

    /// <summary>A lost suit is remembered with its plates and what was found, and comes back without its starvations.</summary>
    [Test]
    public void LostIsRestored()
    {
        var suit = new WGBondedSuit
        {
            Owned = true,
            OwnedPlates = new List<ProtoId<ModPatternPrototype>> { Engineer, Volta },
            FoundPlates = new List<ProtoId<ModPatternPrototype>> { Volta },
            Plate = Engineer,
            Modules = new List<EntProtoId> { "ModsuitModuleGps" },
            Neglect = 2,
        }.AsOwned();

        var lost = WGBondedSuitRules.Lost(suit);
        var back = WGBondedSuitRules.Restored(lost);
        Assert.Multiple(() =>
        {
            Assert.That(lost.Owned, Is.False);
            Assert.That(back, Is.Not.Null);
            Assert.That(back!.Owned);
            Assert.That(back.Found, Is.False);
            Assert.That(back.OwnedPlates, Is.EqualTo(new[] { Engineer, Volta }));
            Assert.That(back.FoundPlates, Is.EqualTo(new[] { Volta }));
            Assert.That(back.Plate, Is.EqualTo(Engineer));
            Assert.That(back.Modules, Is.Empty, "they went with the harness");
            Assert.That(back.Neglect, Is.Zero);
            Assert.That(WGBondedSuitRules.Restored(new WGBondedSuit()), Is.Null, "nothing lost, nothing to restore");
        });

        var shop = Shop();
        Assert.That(WGBondedSuitRules.Settle(new WGBondedSuit(), lost, 0, shop).Suit.Lost, Is.EqualTo(lost.Lost), "a save keeps the note");
    }

    [Test]
    public void StillInCountsCopies()
    {
        EntProtoId gps = "ModsuitModuleGps";
        EntProtoId light = "ModsuitModuleFlashlight";
        Assert.Multiple(() =>
        {
            Assert.That(WGBondedSuitRules.StillIn(new[] { gps, gps, light }, new[] { gps }), Is.EqualTo(new[] { gps }));
            Assert.That(WGBondedSuitRules.StillIn(new[] { gps }, new[] { gps, light }), Is.EqualTo(new[] { gps }), "it only ever shrinks");
        });
    }

    [Test]
    public void SellsNothingInTheRound()
    {
        var shop = Shop();
        var stored = new WGBondedSuit
        {
            Owned = true,
            OwnedPlates = new List<ProtoId<ModPatternPrototype>> { Engineer },
            Plate = Engineer,
            Modules = new List<EntProtoId> { "ModsuitModuleGps" },
            Neglect = 1,
        }.AsOwned();

        var none = stored.Clone();
        none.Wanted = false;
        none.Plates.Clear();
        var bonded = WGBondedSuitRules.Settle(none, stored, 10000, shop, inRound: true);
        Assert.Multiple(() =>
        {
            Assert.That(bonded.Balance, Is.EqualTo(10000), "a refused sale pays and costs nothing");
            Assert.That(bonded.Refunded, Is.Zero);
            Assert.That(bonded.Suit.Owned);
            Assert.That(bonded.Suit.OwnedPlates, Is.EqualTo(new[] { Engineer }));
            Assert.That(bonded.Suit.Modules, Has.Count.EqualTo(1));
            Assert.That(bonded.Suit.Neglect, Is.EqualTo(1));
            Assert.That(bonded.Changed, "the client's copy says it was sold");
        });

        // Taking one plate off while buying another: the sale is refused, the purchase goes through.
        var traded = stored.Clone();
        traded.Plates = new List<ProtoId<ModPatternPrototype>> { Volta };
        var bought = WGBondedSuitRules.Settle(traded, stored, 400000, shop, inRound: true);
        Assert.Multiple(() =>
        {
            Assert.That(bought.Suit.OwnedPlates, Is.EquivalentTo(new[] { Engineer, Volta }));
            Assert.That(bought.Balance, Is.Zero);
        });

        Assert.That(WGBondedSuitRules.Settle(none, stored, 10000, shop).Suit.Owned, Is.False, "out of the round it sells");
        Assert.That(WGBondedSuitRules.Settle(stored, stored, 10000, shop, inRound: true).Changed, Is.False, "nothing asked for, nothing changed");
    }

    [Test]
    public void BothTabsShareOneBill()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new WGCreatorBill(500000, 0, 800000, 0).Covered(1000000), Is.False, "each fits the balance alone, not both");
            Assert.That(new WGCreatorBill(200000, 0, 800000, 0).Covered(1000000));
            Assert.That(new WGCreatorBill(0, 100000, 800000, 0).Covered(700000), "sold augments pay for the suit");
            Assert.That(new WGCreatorBill(500000, 0, 0, 400000).Covered(200000), Is.False, "augments are bought before the suit is sold");
            Assert.That(new WGCreatorBill(0, 0, 0, 400000).Covered(0), "a sale never falls short");
        });
    }

    [Test]
    public void StartingPlateIsCivilianAndOwned()
    {
        var shop = Shop();
        var owned = new List<ProtoId<ModPatternPrototype>> { Engineer, Volta };
        Assert.Multiple(() =>
        {
            Assert.That(WGBondedSuitRules.StartingPlate(Engineer, owned, shop), Is.EqualTo(Engineer));
            Assert.That(WGBondedSuitRules.StartingPlate(Volta, owned, shop), Is.Null, "a faction plate is never the default");
            Assert.That(WGBondedSuitRules.StartingPlate(Zastavnik, owned, shop), Is.Null, "a plate not owned");
            Assert.That(WGBondedSuitRules.StartingPlate(shop.Standard, owned, shop), Is.Null, "Standard is stored as none");
        });
    }

    /// <summary>Nothing stores the serial, so it has to come out the same for a buyer and slot on every server start.</summary>
    [Test]
    public void SerialIsFixed()
    {
        var user = new NetUserId(new Guid("7d3f0c52-1a7e-4e0b-9f0e-5f1c2b3a4d5e"));
        var other = new NetUserId(new Guid("0b1c2d3e-4f50-6172-8394-a5b6c7d8e9f0"));
        var serial = new WGBondedSuitOwner(user, 0).Serial;
        Assert.Multiple(() =>
        {
            Assert.That(serial, Is.EqualTo(1086), "changing how it is worked out gives every buyer a stranger");
            Assert.That(new WGBondedSuitOwner(user, 1).Serial, Is.Not.EqualTo(serial), "each character has their own");
            Assert.That(new WGBondedSuitOwner(other, 0).Serial, Is.Not.EqualTo(serial));
            for (var slot = 0; slot < 50; slot++)
            {
                Assert.That(new WGBondedSuitOwner(other, slot).Serial, Is.InRange(1000, 9999));
            }
        });
    }

    [Test]
    public void StoredColumns()
    {
        var ids = new List<ProtoId<ModPatternPrototype>> { Engineer, Volta };
        var stored = WGBondedSuitRules.ToStored(ids);
        Assert.Multiple(() =>
        {
            Assert.That(stored, Is.EqualTo("WGPatternEngineer,WGPatternVolta"));
            Assert.That(WGBondedSuitRules.FromStored(stored), Is.EqualTo(new[] { "WGPatternEngineer", "WGPatternVolta" }));
            Assert.That(WGBondedSuitRules.FromStored(""), Is.Empty);
            Assert.That(WGBondedSuitRules.FromStored(null), Is.Empty);
        });
    }
}
