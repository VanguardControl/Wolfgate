#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Server._Mono.Persistence;
using Content.Server._NF.Bank;
using Content.Server._WG.Augments;
using Content.Server._WG.ProfileSaves;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Augments;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.ProfileSaves;

/// <summary>A server change to a character that is asked for while a contract payment is being saved leaves the payment as it was made.</summary>
[TestFixture]
[TestOf(typeof(ServerPreferencesManager))]
public sealed class PendingPaymentTest
{
    private const int Slot = 0;
    private const int Start = 2000000;
    private const int Paid = 1000;
    private const int Banked = 300;
    private const string Dna = "Bio:DNA:WGSecondaryHeart=3";
    private const string Flag = "WGPendingPaymentTest";
    private static readonly ProtoId<WGAugmentPrototype> Eyes = "WGAugmentCyberEyes";
    private static readonly ProtoId<WGAugmentPrototype> Implant = "WGAugmentOpticalCamo";
    private static readonly ProtoId<WGAugmentPrototype> Leg = "WGAugmentCyberLeftLeg";

    public enum Change
    {
        /// <summary>Someone else keeps the eyes.</summary>
        Stolen,

        /// <summary>The character is left behind and loses both.</summary>
        Forfeit,

        /// <summary>The body is saved without the leg it lost.</summary>
        Body,

        /// <summary>The same, and an implant was bought in the creator just before.</summary>
        Bought,

        /// <summary>The same, and the eyes were sold in the creator just before.</summary>
        Sold,

        Flag,

        /// <summary>Staff save mutations, after the black goo and ichor in the bank changed.</summary>
        Mutations,

        /// <summary>Staff set the black goo in the bank, after it and the ichor changed.</summary>
        Goo,

        /// <summary>Money for or from a player who may be away, from a profile read before the payment.</summary>
        Deposit,
        Withdrawal,

        /// <summary>A withdrawal the balance covered only before the payment.</summary>
        TooMuch,
    }

    [TestCase(Change.Stolen, true)]
    [TestCase(Change.Stolen, false)]
    [TestCase(Change.Forfeit, true)]
    [TestCase(Change.Forfeit, false)]
    [TestCase(Change.Body, true)]
    [TestCase(Change.Body, false)]
    [TestCase(Change.Bought, true)]
    [TestCase(Change.Sold, true)]
    [TestCase(Change.Flag, true)]
    [TestCase(Change.Mutations, true)]
    [TestCase(Change.Goo, true)]
    [TestCase(Change.Deposit, true)]
    [TestCase(Change.Deposit, false)]
    [TestCase(Change.Withdrawal, true)]
    [TestCase(Change.Withdrawal, false)]
    [TestCase(Change.TooMuch, true)]
    [TestCase(Change.TooMuch, false)]
    public async Task PaymentIsKeptTest(Change change, bool online)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var db = server.ResolveDependency<IServerDbManager>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var augments = server.System<WGAugmentSystem>();
        var map = await pair.CreateTestMap();

        var eyes = new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.Eyes] = new(Eyes, null) };
        var both = new Dictionary<WGAugmentPlace, WGAugmentChoice>(eyes) { [WGAugmentSlot.LeftLeg] = new(Leg, "WGAugmentStyleCyborg") };
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human")
            .WithBankBalance(Start)
            .WithAugments(both)
            .WithAugmentUnlocks(new[] { Leg, Eyes });
        // Mutations and cyberware exclude each other.
        var bio = change is Change.Mutations or Change.Goo;
        if (bio)
            profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(Start).WithBioAugments("", 100, 100);

        var user = online ? pair.Player!.UserId : new NetUserId(Guid.NewGuid());
        var other = new NetUserId(Guid.NewGuid());
        await db.InitPrefsAsync(other, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(0), default);
        if (online)
        {
            Task save = default!;
            await server.WaitPost(() => save = prefs.SetProfile(user, Slot, profile));
            await PoolManager.WaitUntil(server, () => save.IsCompleted, maxTicks: 300);
            await save;
        }
        else
        {
            await db.InitPrefsAsync(user, profile, default);
        }

        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var ev = new WGApplyAugmentsEvent(HumanoidCharacterProfile.DefaultWithSpecies("Human").WithAugments(eyes));
            entMan.EventBus.RaiseLocalEvent(mob, ref ev);
        });

        var before = online ? prefs.GetPreferences(user) : (await db.GetPlayerPreferencesAsync(user, default))!;
        var known = (HumanoidCharacterProfile) before.Characters[Slot];
        var price = server.ProtoMan.Index(Implant).Price;
        var refund = WGAugmentRules.Refund(server.ProtoMan.Index(Eyes));
        Assert.That(price, Is.GreaterThan(0).And.LessThan(Start - Paid));
        Assert.That(refund, Is.GreaterThan(0));

        Task<bool> payment = default!;
        var changed = Task.CompletedTask;
        var edited = Task.CompletedTask;
        int? told = null;
        await server.WaitAssertion(() =>
        {
            // The payment waits behind this in the player's saves.
            var release = new TaskCompletionSource();
            var writes = (WGUserWriteQueue) typeof(ServerDbManager)
                .GetField("_wgProfileWrites", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(db)!;
            _ = writes.Run(user, () => release.Task);
            try
            {
                var bank = server.System<BankSystem>();
                payment = bank.PayVipers([new WGVgPayment(user, Slot, -Paid, Start), new WGVgPayment(other, Slot, Paid, 0)], true);
                var played = new WGAugmentSystem.PlayedCharacter(Slot, EntityUid.Invalid, mob, new(both), new HashSet<WGAugmentPick>());
                switch (change)
                {
                    case Change.Stolen:
                        changed = augments.Revoke(new WGAugmentOwner(user, Slot), [new WGAugmentPick(Eyes)]);
                        break;
                    case Change.Forfeit:
                        changed = augments.Forfeit(user, played, "wg-augments-forfeit")!;
                        break;
                    case Change.Body:
                        changed = augments.SaveBody(user, played, mob)!;
                        break;
                    case Change.Bought:
                        edited = prefs.SetProfile(user, Slot, known.WithAugmentImplants([new WGAugmentPick(Implant)]), authoritative: false);
                        changed = augments.SaveBody(user, played, mob)!;
                        break;
                    case Change.Sold:
                        edited = prefs.SetProfile(user, Slot,
                            known.WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.LeftLeg] = both[WGAugmentSlot.LeftLeg] })
                                .WithAugmentSales([Eyes]),
                            authoritative: false);
                        changed = augments.SaveBody(user, played, mob)!;
                        break;
                    case Change.Mutations:
                    case Change.Goo:
                        edited = prefs.EditProfile(user, Slot, latest => latest.WithBioAugments("", 40, 30));
                        var account = new WGAugmentSystem.BioAccount(pair.Player!, Slot, known);
                        changed = change == Change.Goo ? augments.SaveBio(account, null, 70) : augments.SaveBio(account, Dna);
                        break;
                    case Change.Deposit:
                        changed = bank.TryBankDepositOffline(user, before, known, Banked, now => told = now);
                        break;
                    case Change.Withdrawal:
                        changed = bank.TryBankWithdrawOffline(user, before, known, Banked, now => told = now);
                        break;
                    case Change.TooMuch:
                        changed = bank.TryBankWithdrawOffline(user, before, known, Start, now => told = now);
                        break;
                    case Change.Flag:
                        Assert.That(server.System<PersistentProfileSystem>().WgAddFlag(user, Slot, profile.Name, Flag));
                        break;
                }

                Assert.That(payment.IsCompleted, Is.False);
                if (change != Change.Flag)
                    Assert.That(changed.IsCompleted, Is.False, "The change didn't wait for the payment.");
            }
            finally
            {
                release.SetResult();
            }
        });
        await PoolManager.WaitUntil(server, () => payment.IsCompleted && edited.IsCompleted && changed.IsCompleted, maxTicks: 300);
        await pair.RunTicksSync(10);
        Assert.That(await payment, Is.True);
        await edited;
        await changed;
        if (changed is Task<bool> banked)
            Assert.That(await banked, Is.EqualTo(change != Change.TooMuch));

        var stored = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(user, default))!.Characters[Slot];
        var balance = Start - Paid + change switch
        {
            Change.Bought => -price,
            Change.Sold => refund,
            Change.Deposit => Banked,
            Change.Withdrawal => -Banked,
            _ => 0,
        };
        Assert.Multiple(() =>
        {
            Assert.That(stored.BankBalance, Is.EqualTo(balance), "The payment was undone, or the change was booked wrong.");
            Assert.That(told, Is.EqualTo(change is Change.Deposit or Change.Withdrawal ? balance : (int?) null));
            if (bio)
            {
                Assert.That(stored.BioAugments, Is.EqualTo(change == Change.Mutations ? Dna : string.Empty));
                Assert.That(stored.BankedGoo, Is.EqualTo(change == Change.Goo ? 70 : 40));
                Assert.That(stored.BankedIchor, Is.EqualTo(30));
            }

            if (change == Change.Bought)
                Assert.That(stored.AugmentImplants, Is.EquivalentTo(new[] { new WGAugmentPick(Implant) }));
            Assert.That(stored.AugmentUnlocks, Is.EquivalentTo(change switch
            {
                Change.Stolen => new[] { Leg },
                Change.Forfeit => Array.Empty<ProtoId<WGAugmentPrototype>>(),
                Change.Body => new[] { Eyes },
                Change.Bought => new[] { Eyes, Implant },
                Change.Mutations or Change.Goo => Array.Empty<ProtoId<WGAugmentPrototype>>(),
                Change.Sold => Array.Empty<ProtoId<WGAugmentPrototype>>(),
                _ => new[] { Leg, Eyes },
            }));
            if (change == Change.Flag)
                Assert.That(stored.Flags, Does.Contain(Flag));
            if (online)
                Assert.That(((HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[Slot]).BankBalance, Is.EqualTo(balance));
        });

        await server.WaitPost(() => entMan.DeleteEntity(mob));
        await pair.CleanReturnAsync();
    }
}
