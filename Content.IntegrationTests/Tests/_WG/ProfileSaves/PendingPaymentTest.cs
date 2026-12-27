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
    private const int Start = 10000;
    private const int Paid = 1000;
    private const string Flag = "WGPendingPaymentTest";
    private static readonly ProtoId<WGAugmentPrototype> Eyes = "WGAugmentCyberEyes";
    private static readonly ProtoId<WGAugmentPrototype> Leg = "WGAugmentCyberLeftLeg";

    public enum Change
    {
        /// <summary>Someone else keeps the eyes.</summary>
        Stolen,

        /// <summary>The character is left behind and loses both.</summary>
        Forfeit,

        /// <summary>The body is saved without the leg it lost.</summary>
        Body,

        Flag,
    }

    [TestCase(Change.Stolen, true)]
    [TestCase(Change.Stolen, false)]
    [TestCase(Change.Forfeit, true)]
    [TestCase(Change.Forfeit, false)]
    [TestCase(Change.Body, true)]
    [TestCase(Change.Body, false)]
    [TestCase(Change.Flag, true)]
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

        Task<bool> payment = default!;
        var changed = Task.CompletedTask;
        await server.WaitAssertion(() =>
        {
            // The payment waits behind this in the player's saves.
            var release = new TaskCompletionSource();
            var writes = (WGUserWriteQueue) typeof(ServerDbManager)
                .GetField("_wgProfileWrites", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(db)!;
            _ = writes.Run(user, () => release.Task);
            try
            {
                payment = server.System<BankSystem>().PayVipers([new WGVgPayment(user, Slot, -Paid, Start), new WGVgPayment(other, Slot, Paid, 0)], true);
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
        await PoolManager.WaitUntil(server, () => payment.IsCompleted && changed.IsCompleted, maxTicks: 300);
        await pair.RunTicksSync(10);
        Assert.That(await payment, Is.True);
        await changed;

        var stored = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(user, default))!.Characters[Slot];
        Assert.Multiple(() =>
        {
            Assert.That(stored.BankBalance, Is.EqualTo(Start - Paid), "The payment was undone.");
            Assert.That(stored.AugmentUnlocks, Is.EquivalentTo(change switch
            {
                Change.Stolen => new[] { Leg },
                Change.Forfeit => Array.Empty<ProtoId<WGAugmentPrototype>>(),
                Change.Body => new[] { Eyes },
                _ => new[] { Leg, Eyes },
            }));
            if (change == Change.Flag)
                Assert.That(stored.Flags, Does.Contain(Flag));
            if (online)
                Assert.That(((HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[Slot]).BankBalance, Is.EqualTo(Start - Paid));
        });

        await server.WaitPost(() => entMan.DeleteEntity(mob));
        await pair.CleanReturnAsync();
    }
}
