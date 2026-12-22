#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Content.Client.Lobby;
using Content.IntegrationTests.Pair;
using Content.Server._WG.AugmentInsurance;
using Content.Server._WG.Augments;
using Content.Server.Cargo.Systems;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._WG.AugmentInsurance;
using Content.Shared._WG.Augments;
using Content.Shared.Body.Systems;
using Content.Shared.Preferences;
using Robust.Client.State;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.AugmentInsurance;

/// <summary>
/// An insured augment costs its fee as the character spawns and pays once when it is lost. Uninsured ones, an Ironman's
/// and those whose fee the bank can't cover pay nothing. One put back in its owner is kept and pays nothing, and one
/// that has been paid for can't be kept by anyone or sold for its full worth.
/// </summary>
[TestFixture]
[TestOf(typeof(WGAugmentSystem))]
public sealed class AugmentInsuranceTest
{
    private const int Balance = 1_000_000;
    private const int Owner = 0;
    private const int Friend = 1;
    private static readonly ProtoId<WGAugmentPrototype> Eyes = "WGAugmentCyberEyes";

    [Test]
    public async Task PaidLossTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var rig = await Rig.Create(pair);
        await rig.Save(Owner, rig.Bought(insured: true));

        EntityUid mob = default;
        EntityUid loose = default;
        await rig.Server.WaitAssertion(() =>
        {
            mob = rig.Spawn();
            Assert.That(rig.Stored(Owner).BankBalance, Is.EqualTo(Balance - rig.Fee), "The fee wasn't taken once at the spawn.");

            // Whoever sells the eyes gets what the insurance doesn't pay.
            var pricing = rig.Server.System<PricingSystem>();
            var inHead = pricing.GetPrice(rig.EyesOf(mob));
            loose = rig.CutOut(mob).Eyes;
            Assert.That(pricing.GetPrice(loose) - inHead, Is.EqualTo(rig.Refund - rig.Payout));
        });

        // Respawning without cryo loses the eyes, which pays for them.
        await rig.Run(() => rig.Augments.ForfeitAugments(rig.Session));
        await rig.Check(Owner, Balance - rig.Fee + rig.Payout, owned: false);

        // Neither another respawn nor the sale of the eyes pays again.
        await rig.Run(() => rig.Augments.ForfeitAugments(rig.Session));
        await rig.Run(() => rig.Augments.LoseDestroyed((loose, rig.Entities.GetComponent<WGAugmentPaidComponent>(loose))));
        await rig.Check(Owner, Balance - rig.Fee + rig.Payout, owned: false);

        // Nor does a friend who ends the round with them own them.
        await rig.Save(Friend, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(Balance));
        EntityUid friend = default;
        await rig.Server.WaitPost(() =>
        {
            friend = rig.Entities.SpawnAttachedTo("MobHuman", rig.Coords);
            var (own, head) = rig.CutOut(friend);
            rig.Entities.DeleteEntity(own);
            rig.PutIn(loose, head);
        });
        await rig.Run(() => rig.Augments.SaveBody(rig.User,
            new WGAugmentSystem.PlayedCharacter(Friend, EntityUid.Invalid, friend, new(), new()), friend));
        await rig.Check(Friend, Balance, owned: false);

        await rig.Delete(mob, friend);
        await pair.CleanReturnAsync();
    }

    /// <summary>A part sold or destroyed while its owner lives pays them, and their later death doesn't.</summary>
    [Test]
    public async Task SoldLossTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var rig = await Rig.Create(pair);
        await rig.Save(Owner, rig.Bought(insured: true));

        EntityUid mob = default;
        await rig.Server.WaitPost(() => mob = rig.Spawn());
        await rig.Run(() =>
        {
            var loose = rig.CutOut(mob).Eyes;
            var lost = rig.Augments.LoseDestroyed((loose, rig.Entities.GetComponent<WGAugmentPaidComponent>(loose)));
            rig.Entities.DeleteEntity(loose);
            return lost;
        });
        await rig.Check(Owner, Balance - rig.Fee + rig.Payout, owned: false);

        await rig.Run(() => rig.Augments.ForfeitAugments(rig.Session));
        await rig.Check(Owner, Balance - rig.Fee + rig.Payout, owned: false);

        await rig.Delete(mob);
        await pair.CleanReturnAsync();
    }

    [TestCase(false, false, Balance, TestName = "AnUninsuredLossPaysNothing")]
    [TestCase(true, true, Balance, TestName = "AnIronmanCantInsure")]
    [TestCase(true, false, 1, TestName = "AFeeTheBankCantCoverInsuresNothing")]
    public async Task NoCoverTest(bool insured, bool ironman, int balance)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var rig = await Rig.Create(pair);
        await rig.Save(Owner, rig.Bought(insured).WithBankBalance(balance));

        EntityUid mob = default;
        await rig.Server.WaitPost(() => mob = rig.Spawn(ironman));
        await rig.Check(Owner, balance, owned: true);

        await rig.Run(() => rig.Augments.ForfeitAugments(rig.Session));
        await rig.Check(Owner, balance, owned: false);

        await rig.Delete(mob);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PutBackTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var rig = await Rig.Create(pair);
        await rig.Save(Owner, rig.Bought(insured: true));

        // Cut out and put back in, the eyes are still their owner's: they pay nothing.
        EntityUid mob = default;
        await rig.Server.WaitPost(() =>
        {
            mob = rig.Spawn();
            var (eyes, head) = rig.CutOut(mob);
            rig.PutIn(eyes, head);
        });
        await rig.Run(() => rig.SaveOwner(mob));
        await rig.Check(Owner, Balance - rig.Fee, owned: true);

        // Kept in a box while their owner goes into cryo, they are lost and paid for.
        EntityUid boxed = default;
        EntityUid socket = default;
        await rig.Server.WaitPost(() => (boxed, socket) = rig.CutOut(mob));
        await rig.Run(() => rig.SaveOwner(mob));
        await rig.Check(Owner, Balance - rig.Fee + rig.Payout, owned: false);

        // Put back in after that, they work for the round and aren't kept.
        await rig.Server.WaitPost(() => rig.PutIn(boxed, socket));
        await rig.Run(() => rig.SaveOwner(mob));
        await rig.Check(Owner, Balance - rig.Fee + rig.Payout, owned: false);

        await rig.Delete(mob);
        await pair.CleanReturnAsync();
    }

    /// <summary>A copy sold in the creator while its hardware is out of its body pays its insurance instead, once.</summary>
    [Test]
    public async Task ScrappedTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var rig = await Rig.Create(pair);
        await rig.Save(Owner, rig.Bought(insured: true));

        EntityUid mob = default;
        await rig.Server.WaitPost(() =>
        {
            mob = rig.Spawn();
            rig.CutOut(mob);
        });
        await rig.Sell();
        await rig.Check(Owner, Balance - rig.Fee + rig.Payout, owned: false);

        await rig.Run(() => rig.Augments.ForfeitAugments(rig.Session));
        await rig.Check(Owner, Balance - rig.Fee + rig.Payout, owned: false);

        await rig.Delete(mob);
        await pair.CleanReturnAsync();
    }

    /// <summary>Eyes sold after their body was put away take their cover with them, so the next pair costs a fee again.</summary>
    [Test]
    public async Task SoldCoverTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var rig = await Rig.Create(pair);
        await rig.Save(Owner, rig.Bought(insured: true));

        EntityUid mob = default;
        await rig.Server.WaitPost(() => mob = rig.Spawn());
        await rig.Run(() => rig.SaveOwner(mob));
        await rig.Delete(mob);
        await rig.Sell();
        await rig.Check(Owner, Balance - rig.Fee + rig.Refund, owned: false);

        await rig.Save(Owner, rig.Bought(insured: true));
        await rig.Server.WaitPost(() => mob = rig.Spawn());
        await rig.Check(Owner, Balance - rig.Fee, owned: true);

        await rig.Delete(mob);
        await pair.CleanReturnAsync();
    }

    /// <summary>A thief who owns a spare pair keeps the spare, not the insured pair in their head, whose owner is still paid.</summary>
    [Test]
    public async Task SpareCopyTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var rig = await Rig.Create(pair);
        await rig.Save(Friend, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(Balance).WithAugmentUnlocks(new[] { Eyes }));
        await rig.Save(Owner, rig.Bought(insured: true));

        EntityUid mob = default;
        EntityUid friend = default;
        EntityUid stolen = default;
        await rig.Server.WaitPost(() =>
        {
            mob = rig.Spawn();
            stolen = rig.CutOut(mob).Eyes;
            friend = rig.Entities.SpawnAttachedTo("MobHuman", rig.Coords);
            var (own, head) = rig.CutOut(friend);
            rig.Entities.DeleteEntity(own);
            rig.PutIn(stolen, head);
        });
        await rig.Run(() => rig.Augments.SaveBody(rig.User,
            new WGAugmentSystem.PlayedCharacter(Friend, EntityUid.Invalid, friend, new(), new()), friend));
        await rig.Server.WaitAssertion(() =>
        {
            var mark = rig.Entities.GetComponent<WGAugmentPaidComponent>(stolen).Augments[Eyes];
            Assert.That(mark.Owner, Is.EqualTo(new WGAugmentOwner(rig.User, Owner)), "The thief's spare copy took over the mark.");
            Assert.That(mark.Cover, Is.EqualTo(rig.Payout));
            Assert.That(rig.Stored(Friend).Augments, Is.Empty, "The thief kept insured eyes.");
            Assert.That(rig.Stored(Friend).AugmentUnlocks, Has.Count.EqualTo(1), "The thief lost their own spare copy.");
        });

        await rig.Run(() => rig.SaveOwner(mob));
        await rig.Check(Owner, Balance - rig.Fee + rig.Payout, owned: false);

        await rig.Delete(mob, friend);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A payout due while its owner is still reconnecting isn't saved, so nothing is reported and the cover stays. The
    /// next save that takes the eyes pays it.
    /// </summary>
    [Test]
    public async Task ReconnectingTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var rig = await Rig.Create(pair);
        await rig.Save(Owner, rig.Bought(insured: true));
        var owner = new WGAugmentOwner(rig.User, Owner);

        // The refused save is logged as an error.
        var failureLevel = pair.ServerLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
        EntityUid mob = default;
        await rig.Server.WaitPost(() => mob = rig.Spawn());
        rig.SetLoaded(false);
        await rig.Run(() =>
        {
            var loose = rig.CutOut(mob).Eyes;
            var lost = rig.Augments.LoseDestroyed((loose, rig.Entities.GetComponent<WGAugmentPaidComponent>(loose)));
            rig.Entities.DeleteEntity(loose);
            return lost;
        });
        rig.SetLoaded(true);
        pair.ServerLogHandler.FailureLevel = failureLevel;
        await rig.Check(Owner, Balance - rig.Fee, owned: true);
        await rig.Server.WaitAssertion(() => Assert.That(rig.Augments.CoverOf(owner).Copies(Eyes), Is.EqualTo(1), "The cover was used up by a save that never took."));

        await rig.Run(() => rig.SaveOwner(mob));
        await rig.Check(Owner, Balance - rig.Fee + rig.Payout, owned: false);

        await rig.Delete(mob);
        await pair.CleanReturnAsync();
    }

    public enum Loss
    {
        Forfeit,
        Missing,
        Sold,
    }

    /// <summary>A player who has left is paid in the profile in the database, once, whichever way the eyes went.</summary>
    [TestCase(Loss.Forfeit)]
    [TestCase(Loss.Missing)]
    [TestCase(Loss.Sold)]
    public async Task OfflineTest(Loss loss)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var db = server.ResolveDependency<IServerDbManager>();
        var augments = server.System<WGAugmentSystem>();
        var body = server.System<SharedBodySystem>();
        var map = await pair.CreateTestMap();
        var user = new NetUserId(Guid.NewGuid());
        var owner = new WGAugmentOwner(user, 0);
        const int payout = 1234;

        var picked = new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.Eyes] = new(Eyes, null) };
        var bought = HumanoidCharacterProfile.DefaultWithSpecies("Human")
            .WithBankBalance(Balance)
            .WithAugments(picked)
            .WithAugmentUnlocks(new[] { Eyes });
        await db.InitPrefsAsync(user, bought, default);

        // The fee is taken with the player online, so the cover is put there directly.
        EntityUid mob = default;
        WGAugmentSystem.PlayedCharacter played = default!;
        async Task Run(Func<Task?> save)
        {
            Task? task = null;
            await server.WaitPost(() => task = save());
            if (task == null)
                return;

            await PoolManager.WaitUntil(server, () => task.IsCompleted, maxTicks: 300);
            Assert.That(task.IsCompletedSuccessfully, $"The save failed: {task.Exception}");
        }

        await Run(() =>
        {
            mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var apply = new WGApplyAugmentsEvent(bought);
            entities.EventBus.RaiseLocalEvent(mob, ref apply);
            augments.CoverOf(owner).Add(Eyes, payout);
            augments.MarkPaid(mob, bought, owner);
            played = new WGAugmentSystem.PlayedCharacter(0, EntityUid.Invalid, mob, new(picked), new());
            if (loss == Loss.Forfeit)
                return augments.Forfeit(user, played, "wg-augments-forfeit-dead");

            var eyes = body.GetBodyOrgans(mob).First(o => o.Component.SlotId == "eyes").Id;
            body.RemoveOrgan(eyes);
            return loss == Loss.Missing
                ? augments.SaveBody(user, played, mob)
                : augments.LoseDestroyed((eyes, entities.GetComponent<WGAugmentPaidComponent>(eyes)));
        });

        async Task Check()
        {
            var stored = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(user, default))!.Characters[0];
            Assert.Multiple(() =>
            {
                Assert.That(stored.BankBalance, Is.EqualTo(Balance + payout));
                Assert.That(stored.AugmentUnlocks, Is.Empty);
                Assert.That(stored.Augments, Is.Empty);
            });
        }

        await Check();
        await Run(() => augments.Forfeit(user, played, "wg-augments-forfeit-dead"));
        await Check();

        await server.WaitPost(() => entities.DeleteEntity(mob));
        await pair.CleanReturnAsync();
    }

    /// <summary>The choice is stored with the augments, and no setting makes a loss pay more than a sale.</summary>
    [Test]
    public async Task StoredTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var db = server.ResolveDependency<IServerDbManager>();

        async Task<HumanoidCharacterProfile> Stored(HumanoidCharacterProfile profile)
        {
            var user = new NetUserId(Guid.NewGuid());
            await db.InitPrefsAsync(user, profile, default);
            return (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(user, default))!.Characters[0];
        }

        var bought = HumanoidCharacterProfile.DefaultWithSpecies("Human")
            .WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.Eyes] = new(Eyes, null) })
            .WithAugmentUnlocks(new[] { Eyes });
        var insured = await Stored(bought.WithAugmentInsurance(true));
        var plain = await Stored(bought);
        Assert.Multiple(() =>
        {
            Assert.That(insured.AugmentInsurance, Is.True);
            Assert.That(insured.Augments, Is.EquivalentTo(bought.Augments), "Storing the choice changed the augments.");
            Assert.That(plain.AugmentInsurance, Is.False);
        });

        await server.WaitAssertion(() =>
        {
            foreach (var augment in server.ProtoMan.EnumeratePrototypes<WGAugmentPrototype>())
            {
                Assert.That(WGAugmentInsuranceRules.Payout(augment, 1f), Is.LessThanOrEqualTo(WGAugmentRules.Refund(augment)), augment.ID);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Each insured copy pays once, one that wasn't insured pays nothing, and a failed save's copies are insured again.</summary>
    [Test]
    public void CoverTest()
    {
        var two = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithAugmentUnlocks(new[] { Eyes, Eyes });
        var one = two.WithAugmentUnlocks(new[] { Eyes });
        var none = two.WithAugmentUnlocks(Array.Empty<ProtoId<WGAugmentPrototype>>());
        var cover = new WGAugmentCover();
        Assert.That(cover.Claim(two, none), Is.Null);

        cover.Add(Eyes, 100);
        Assert.That(cover.Claim(two, two), Is.Null, "Nothing was lost.");
        var claim = cover.Claim(two, none);
        Assert.That(claim?.Payout, Is.EqualTo(100), "Only one of the two copies was insured.");
        Assert.That(cover.Claim(two, none), Is.Null, "The same copy paid twice.");

        cover.Restore(claim!);
        cover.Add(Eyes, 100);
        Assert.That(cover.Claim(two, one)?.Payout, Is.EqualTo(100));
        Assert.That(cover.Claim(one, none)?.Payout, Is.EqualTo(100));
        Assert.That(cover.Payout(Eyes), Is.Zero);
        Assert.That(claim!.AddTo(one.WithBankBalance(int.MaxValue - 1)).BankBalance, Is.EqualTo(int.MaxValue));
    }

    /// <summary>A player in the lobby with a character that owns cyber eyes, and what insuring them costs and pays.</summary>
    private sealed class Rig
    {
        public readonly TestPair Pair;
        public readonly WGAugmentSystem Augments;
        public readonly NetUserId User;
        public readonly EntityCoordinates Coords;
        public readonly int Refund;
        public readonly int Fee;
        public readonly int Payout;

        private readonly IServerPreferencesManager _prefs;
        private readonly SharedBodySystem _body;
        private readonly Dictionary<WGAugmentPlace, WGAugmentChoice> _picked = new() { [WGAugmentSlot.Eyes] = new(Eyes, null) };

        public Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance Server => Pair.Server;
        public IEntityManager Entities => Server.EntMan;
        public Robust.Shared.Player.ICommonSession Session => Server.ResolveDependency<IPlayerManager>().GetSessionById(User);

        private Rig(TestPair pair, NetUserId user, EntityCoordinates coords)
        {
            Pair = pair;
            User = user;
            Coords = coords;
            Augments = pair.Server.System<WGAugmentSystem>();
            _prefs = pair.Server.ResolveDependency<IServerPreferencesManager>();
            _body = pair.Server.System<SharedBodySystem>();

            var cfg = pair.Server.ResolveDependency<IConfigurationManager>();
            var augment = pair.Server.ProtoMan.Index(Eyes);
            Refund = WGAugmentRules.Refund(augment);
            Fee = WGAugmentInsuranceRules.Fee(augment, cfg.GetCVar(WGAugmentInsuranceCVars.Fee));
            Payout = WGAugmentInsuranceRules.Payout(augment, cfg.GetCVar(WGAugmentInsuranceCVars.Payout));
            Assert.That(Fee, Is.GreaterThan(0));
            Assert.That(Payout, Is.GreaterThan(Fee));
        }

        public static async Task<Rig> Create(TestPair pair)
        {
            var map = await pair.CreateTestMap();
            var states = pair.Client.ResolveDependency<IStateManager>();
            await pair.RunTicksSync(1);
            await PoolManager.WaitUntil(pair.Client, () => states.CurrentState is LobbyState, 600);
            var user = pair.Client.ResolveDependency<IClientNetManager>().ServerChannel!.UserId;
            return new Rig(pair, user, map.GridCoords);
        }

        public HumanoidCharacterProfile Bought(bool insured)
        {
            return HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithBankBalance(Balance)
                .WithAugments(_picked)
                .WithAugmentUnlocks(new[] { Eyes })
                .WithAugmentInsurance(insured);
        }

        public HumanoidCharacterProfile Stored(int slot) => (HumanoidCharacterProfile) _prefs.GetPreferences(User).Characters[slot];

        public Task Save(int slot, HumanoidCharacterProfile profile) => Run(() => _prefs.SetProfile(User, slot, profile));

        /// <summary>Sells the owner's eyes in the creator, as their client would ask to.</summary>
        public Task Sell()
        {
            return Run(() => _prefs.SetProfile(User,
                Owner,
                Stored(Owner).WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice>()).WithAugmentSales(new[] { Eyes }),
                authoritative: false));
        }

        /// <summary>Puts the player's preferences in the state they are in while they reconnect, or back.</summary>
        public void SetLoaded(bool loaded)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var cache = (IDictionary) typeof(ServerPreferencesManager).GetField("_cachedPlayerPrefs", flags)!.GetValue(_prefs)!;
            var data = cache[User]!;
            data.GetType().GetField("PrefsLoaded", flags)!.SetValue(data, loaded);
        }

        /// <summary>Starts a save on the server and ticks until it is written.</summary>
        public async Task Run(Func<Task?> save)
        {
            Task? task = null;
            await Server.WaitPost(() => task = save());
            if (task == null)
                return;

            await PoolManager.WaitUntil(Server, () => task.IsCompleted, maxTicks: 300);
            Assert.That(task.IsCompletedSuccessfully, $"The save failed: {task.Exception}");
        }

        public async Task Check(int slot, int balance, bool owned)
        {
            await Server.WaitAssertion(() => Assert.Multiple(() =>
            {
                Assert.That(Stored(slot).BankBalance, Is.EqualTo(balance));
                Assert.That(Stored(slot).AugmentUnlocks, Has.Count.EqualTo(owned ? 1 : 0));
                Assert.That(Stored(slot).Augments, Has.Count.EqualTo(owned ? 1 : 0));
            }));
        }

        /// <summary>Spawns the owner with their eyes, as joining the round does.</summary>
        public EntityUid Spawn(bool ironman = false)
        {
            var profile = Stored(Owner);
            var mob = Entities.SpawnAttachedTo("MobHuman", Coords);
            var apply = new WGApplyAugmentsEvent(profile);
            Entities.EventBus.RaiseLocalEvent(mob, ref apply);
            if (ironman)
                Entities.EnsureComponent<IronmanComponent>(mob);
            Augments.OnSpawned(mob, User, profile, new WGAugmentSpawnSlot(Owner, EntityUid.Invalid));
            return mob;
        }

        public Task? SaveOwner(EntityUid mob)
        {
            return Augments.SaveBody(User, new WGAugmentSystem.PlayedCharacter(Owner, EntityUid.Invalid, mob, new(_picked), new()), mob);
        }

        public EntityUid EyesOf(EntityUid mob) => _body.GetBodyOrgans(mob).First(o => o.Component.SlotId == "eyes").Id;

        public (EntityUid Eyes, EntityUid Head) CutOut(EntityUid mob)
        {
            var eyes = EyesOf(mob);
            var head = Entities.GetComponent<TransformComponent>(eyes).ParentUid;
            _body.RemoveOrgan(eyes);
            return (eyes, head);
        }

        public void PutIn(EntityUid eyes, EntityUid head)
        {
            Assert.That(_body.InsertOrgan(head, eyes, "eyes"), "The eyes didn't go in.");
        }

        public async Task Delete(params EntityUid[] uids)
        {
            await Server.WaitPost(() =>
            {
                foreach (var uid in uids)
                {
                    Entities.DeleteEntity(uid);
                }
            });
        }
    }
}
