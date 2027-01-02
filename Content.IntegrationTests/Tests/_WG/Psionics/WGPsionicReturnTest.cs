#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Crossing;
using Content.IntegrationTests.Tests._WG.SideServer;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Crossing;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Academy;
using Content.Server._WG.Psionics.Afloat;
using Content.Server._WG.Psionics.Keystones;
using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.Psionics.Undertow;
using Content.Server._WG.SideServer;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Crossing;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Academy;
using Content.Shared._WG.Psionics.Afloat;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics.Ways;
using Content.Shared.Actions;
using Content.Shared.Cargo.Components;
using Content.Shared.GameTicking;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>
/// A body that comes back out of a file, or from the other server, is a copy of what its character once was. What they are is
/// in their record, which is read again as their player gets in, and only then written.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPsionicPersistenceSystem))]
public sealed class WGPsionicReturnTest
{
    private const string Human = "MobHuman";
    private const string Hush = "WGPsionicHush";
    private const string Stasis = "WGPsionicStasis";
    private const string Planet = "WGSurfaceMerak";

    /// <summary>A saved character, the player it is, and ground for their bodies.</summary>
    private sealed class Life : IAsyncDisposable
    {
        public TestPair Pair = default!;
        public IServerDbManager Db = default!;
        public TestMapData Map = default!;
        public int Id;

        public IEntityManager EntMan => Pair.Server.EntMan;
        public WGPsionicsSystem Psionics => Pair.Server.System<WGPsionicsSystem>();
        public WGPsionicPersistenceSystem Persistence => Pair.Server.System<WGPsionicPersistenceSystem>();
        public NetUserId User => Pair.Player!.UserId;

        public static async Task<Life> Begin()
        {
            var life = new Life { Pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true }) };
            life.Db = life.Pair.Server.ResolveDependency<IServerDbManager>();
            life.Id = (await life.Db.GetProfileIdsAsync(life.User.UserId))[0];
            life.Map = await WolfmedGameTest.CreateTestMap(life.Pair);
            return life;
        }

        /// <summary>A body of the character, as it is once it has been read.</summary>
        public EntityUid Body(int level, string discipline = Hush)
        {
            var body = EntMan.SpawnAttachedTo(Human, Map.GridCoords);
            Psionics.MakePsion(body, level, discipline);
            Persistence.SetCharacter(body, Id);
            return body;
        }

        public async Task<EntityUid> Trip(EntityUid body)
        {
            return (await WGPsionicTrip.Take(Pair, [(body, Map.GridCoords)], true))[0];
        }

        /// <summary>Their player gets in, and their record is read.</summary>
        public async Task GetIn(EntityUid body)
        {
            await Pair.Server.WaitPost(() => Pair.Server.PlayerMan.SetAttachedEntity(Pair.Player!, body));
            await Read(body);
        }

        public Task GetOut() => Pair.Server.WaitPost(() => Pair.Server.PlayerMan.SetAttachedEntity(Pair.Player!, null));

        /// <summary>They join the round as this character, in a new body.</summary>
        public async Task<EntityUid> Spawn()
        {
            EntityUid body = default;
            await Pair.Server.WaitPost(() =>
            {
                var station = EntMan.Spawn(null, MapCoordinates.Nullspace);
                var profile = (HumanoidCharacterProfile) Pair.Server.ResolveDependency<IServerPreferencesManager>().GetPreferences(User).Characters[0];
                body = EntMan.SpawnAttachedTo(Human, Map.GridCoords);
                Pair.Server.PlayerMan.SetAttachedEntity(Pair.Player!, body);
                EntMan.EventBus.RaiseLocalEvent(body, new PlayerSpawnCompleteEvent(body, Pair.Player!, null, false, true, 1, station, profile), true);
            });
            await Read(body);
            return body;
        }

        private async Task Read(EntityUid body)
        {
            await WGPsionicTrip.WaitFor(Pair, () => EntMan.GetComponent<WGPsionicCharacterComponent>(body) is { Loaded: true, Reading: false }, "Their record was never read.");
        }

        public async Task Write(EntityUid body)
        {
            Task? write = null;
            await Pair.Server.WaitPost(() => write = Persistence.Save(body));
            Assert.That(write, Is.Not.Null, "Nothing of theirs is written any more.");
            await write!;
        }

        public WGPsionComponent Psion(EntityUid body) => EntMan.GetComponent<WGPsionComponent>(body);

        public async ValueTask DisposeAsync()
        {
            if (TestContext.CurrentContext.Result.FailCount == 0)
            {
                await Db.DeletePsionAsync(Id);
                await Pair.CleanReturnAsync();
            }

            await Pair.DisposeAsync();
        }
    }

    [Test]
    public async Task WhatTheyLearnAfterwardsIsKept()
    {
        await using var life = await Life.Begin();
        EntityUid body = default;
        await life.Pair.Server.WaitPost(() => body = life.Body(2));
        body = await life.Trip(body);
        Assert.That((await life.Db.GetPsionAsync(life.Id))?.Rank, Is.EqualTo(2), "They left without being saved.");

        await life.GetIn(body);
        await life.Pair.Server.WaitAssertion(() =>
        {
            Assert.That(life.Psion(body).Rank, Is.EqualTo(2));
            Assert.That(life.Persistence.Portrait(life.Id), Is.Not.Null, "Nobody knows their face any more.");
            life.Psionics.MakePsion(body, 3);
        });
        await life.Write(body);
        Assert.That((await life.Db.GetPsionAsync(life.Id))?.Rank, Is.EqualTo(3));
    }

    /// <summary>They went on as this character on the main server, while this body slept for weeks.</summary>
    [Test]
    public async Task TheRecordCountsAndNotTheBody()
    {
        await using var life = await Life.Begin();
        EntityUid body = default;
        await life.Pair.Server.WaitAssertion(() =>
        {
            body = life.Body(2);
            var psion = new Entity<WGPsionComponent>(body, life.Psion(body));
            Assert.That(life.Psionics.GrantKeystone(psion, WGPsionicLanceSystem.Power));
            Assert.That(psion.Comp.Powers.Select(power => power.Id), Does.Contain(WGPsionicLanceSystem.Power));
        });
        body = await life.Trip(body);
        await life.Db.SavePsionAsync(new WolfgatePsion { ProfileId = life.Id, Rank = 4, PrimaryDiscipline = Stasis, Experience = 12f, Colour = "#FF8800FF" });

        await life.GetIn(body);
        await life.Pair.Server.WaitAssertion(() =>
        {
            var psion = life.Psion(body);
            Assert.That((psion.Rank, psion.Primary?.Id, psion.Experience), Is.EqualTo((4, Stasis, 12f)));
            Assert.That(psion.Keystones, Is.Empty, "A Keystone that was taken back came back with the body.");
            Assert.That(psion.Powers.Select(power => power.Id), Does.Not.Contain(WGPsionicLanceSystem.Power));
            Assert.That(psion.Unsaved, Is.False);
            AssertButtons(life.EntMan, body);
        });
    }

    /// <summary>Psionics was taken from them for good meanwhile. The trait makes a latent of whoever has it, record or none.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task WithNoRecordTheyAreNoEsper(bool trait)
    {
        await using var life = await Life.Begin();
        EntityUid body = default;
        await life.Pair.Server.WaitPost(() =>
        {
            body = life.Body(3);
            if (trait)
                life.EntMan.EnsureComponent<WGStillMindComponent>(body);
        });
        body = await life.Trip(body);
        await life.Db.DeletePsionAsync(life.Id);

        await life.GetIn(body);
        await life.Pair.Server.WaitAssertion(() =>
        {
            Assert.That(life.EntMan.TryGetComponent<WGPsionComponent>(body, out var psion), Is.EqualTo(trait));
            if (trait)
                Assert.That((psion!.Rank, psion.Primary), Is.EqualTo((0, (Robust.Shared.Prototypes.ProtoId<WGPsionicDisciplinePrototype>?) null)));
        });
        Assert.That(await life.Db.GetPsionAsync(life.Id), Is.Null, "The body wrote down what it was.");
    }

    /// <summary>A side server writes nothing. What staff give there outlasts a lost connection, but not what the main server saves meanwhile.</summary>
    [Test]
    public async Task WhatStaffGiveOnASideServerStaysUntilTheRecordChanges()
    {
        await using var life = await Life.Begin();
        await life.Db.SavePsionAsync(new WolfgatePsion { ProfileId = life.Id, Rank = 1, PrimaryDiscipline = Hush, Colour = "#6FB6FFFF" });
        WGPsionicSideServerTest.SetRole(life.Pair.Server, WGSideRole.Side);
        try
        {
            var body = await life.Spawn();
            await life.Pair.Server.WaitPost(() => life.Psionics.MakePsion(body, 6));
            await life.GetOut();
            await life.GetIn(body);
            await life.Pair.Server.WaitAssertion(() => Assert.That(life.Psion(body).Rank, Is.EqualTo(6)));

            await life.GetOut();
            await life.Db.SavePsionAsync(new WolfgatePsion { ProfileId = life.Id, Rank = 2, PrimaryDiscipline = Hush, Colour = "#6FB6FFFF" });
            await life.GetIn(body);
            await life.Pair.Server.WaitAssertion(() => Assert.That(life.Psion(body).Rank, Is.EqualTo(2)));
        }
        finally
        {
            WGPsionicSideServerTest.SetRole(life.Pair.Server, WGSideRole.Off);
        }
    }

    /// <summary>A signed Esper has their certificate printed as they come aboard. Coming back to a body isn't that.</summary>
    [Test]
    public async Task NobodyIsGivenASecondCertificate()
    {
        await using var life = await Life.Begin();
        var register = life.Pair.Server.System<WGEsperRegisterSystem>();
        await life.Db.SavePsionAsync(new WolfgatePsion { ProfileId = life.Id, Rank = 2, PrimaryDiscipline = Hush, Colour = "#6FB6FFFF" });
        await life.Db.SaveEsperFileAsync(new WolfgateEsperFile
        {
            ProfileId = life.Id, Number = 90002, Name = "Ada Lark", Species = "Human", Seen = "", Certificate = (int) WGEsperCertificate.Spark, Signer = "Bo Reed",
        });

        // A side server reads the register for everybody who comes, so the file above is found without a new round.
        WGPsionicSideServerTest.SetRole(life.Pair.Server, WGSideRole.Side);
        try
        {
            var body = await life.Spawn();
            await WGPsionicTrip.WaitFor(life.Pair, () => Cards() == 1, "They have no certificate.");
            body = await life.Trip(body);
            await life.GetIn(body);
            await life.Pair.RunSeconds(2);
            Assert.That(Cards(), Is.EqualTo(1), "There are two of them.");
            await life.Pair.Server.WaitAssertion(() => Assert.That(register.Aboard(life.Id), "The register doesn't know that they are here."));
        }
        finally
        {
            WGPsionicSideServerTest.SetRole(life.Pair.Server, WGSideRole.Off);
            await life.Db.DeleteEsperFileAsync(life.Id);
            await life.Pair.Server.WaitPost(() => register.Forget(life.Id));
        }

        return;

        int Cards() => life.EntMan.EntityQuery<WGEsperCertificateComponent>(true).Count(card => card.ProfileId == life.Id);
    }

    /// <summary>Their player only gets into a body if nothing throws on the way, and a gift asleep in a machine did.</summary>
    [Test]
    public async Task AGiftAsleepInAMachineSleepsOn()
    {
        await using var life = await Life.Begin();
        await life.Db.SavePsionAsync(new WolfgatePsion { ProfileId = life.Id, Rank = 4, PrimaryDiscipline = Hush, Colour = "#6FB6FFFF" });
        EntityUid body = default;
        await life.Pair.Server.WaitPost(() =>
        {
            body = life.Body(4);
            life.Pair.Server.System<SharedHumanoidAppearanceSystem>()
                .LoadProfile(body, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBiotype(WGBiotype.Synthetic));
        });
        Assert.That(life.EntMan.HasComponent<WGPsionComponent>(body), Is.False);
        Assert.That(life.EntMan.HasComponent<WGPsionicAwaitedComponent>(body));
        body = await life.Trip(body);

        await life.GetIn(body);
        await life.Pair.Server.WaitAssertion(() =>
        {
            Assert.That(life.EntMan.HasComponent<WGPsionComponent>(body), Is.False, "It woke up in a machine.");
            Assert.That(life.EntMan.HasComponent<WGPsionicAwaitedComponent>(body), "It is forgotten.");
            life.Pair.Server.System<SharedHumanoidAppearanceSystem>()
                .LoadProfile(body, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBiotype(WGBiotype.Organic));
            Assert.That(life.Psion(body).Rank, Is.EqualTo(4), "It never came back with the flesh.");
        });
    }

    /// <summary>A player can join again as the same character, and go back to the body they had before.</summary>
    [Test]
    public async Task OnlyTheBodyTheyAreInIsWritten()
    {
        await using var life = await Life.Begin();
        EntityUid first = default;
        await life.Pair.Server.WaitPost(() =>
        {
            first = life.Body(2);
            life.Psionics.MakePsion(first, 3);
        });
        var second = await life.Spawn();
        await life.Pair.Server.WaitAssertion(() =>
        {
            Assert.That(life.Psion(second).Rank, Is.EqualTo(3), "What they had just learnt was left in the other body.");
            life.Psionics.MakePsion(second, 4);
            life.Psionics.MakePsion(first, 6);
            Assert.That(life.Persistence.Save(first), Is.Null, "The body they left still writes.");
        });

        await life.GetIn(first);
        await life.Pair.Server.WaitAssertion(() =>
        {
            Assert.That(life.Psion(first).Rank, Is.EqualTo(4));
            Assert.That(life.Persistence.Save(second), Is.Null, "Two bodies write for one character.");
        });
    }

    /// <summary>What can be earned in a round can be earned again in the next, in a body that was asleep in between.</summary>
    [Test]
    public async Task ANewRoundHasItsOwnCaps()
    {
        await using var life = await Life.Begin();
        await life.Pair.Server.WaitAssertion(() =>
        {
            var progression = life.Pair.Server.System<WGPsionicProgressionSystem>();
            var body = life.Body(2);
            var psion = new Entity<WGPsionComponent>(body, life.Psion(body));
            progression.Stillness(psion, 100000f);
            var all = progression.EarnedThisRound(psion);
            Assert.That(all, Is.GreaterThan(0f));
            progression.Stillness(psion, 100000f);
            Assert.That(progression.EarnedThisRound(psion), Is.EqualTo(all), "There is no cap.");

            psion.Comp.EarnedRound = life.Pair.Server.System<GameTicker>().RoundId - 1;
            Assert.That(progression.EarnedThisRound(psion), Is.Zero);
            progression.Stillness(psion, 100000f);
            Assert.That(progression.EarnedThisRound(psion), Is.EqualTo(all));
        });
    }

    /// <summary>All the way through the real crossing and back: once under the surface, once with money and a certificate in the air.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task AnEsperWalksOverAndBack(bool sunk)
    {
        var (pair, body) = await SideGameTest.Player();
        await using (var role = await SideGameTest.InRole.Begin(pair, WGSideRole.Main))
        {
            var server = pair.Server;
            var entMan = server.EntMan;
            var psionics = server.System<WGPsionicsSystem>();
            var persistence = server.System<WGPsionicPersistenceSystem>();
            var hands = server.System<SharedHandsSystem>();
            var crossing = server.System<WGCrossingSystem>();
            var db = server.ResolveDependency<IServerDbManager>();
            var user = pair.Player!.UserId;
            var id = (await db.GetProfileIdsAsync(user.UserId))[0];
            EntityUid cash = default;
            await server.WaitAssertion(() =>
            {
                var minds = server.System<SharedMindSystem>();
                minds.TransferTo(minds.GetOrCreateMind(user), body, ghostCheckOverride: true, createGhost: false);
                var psion = psionics.MakePsion(body, 6, "WGPsionicKinesis")!.Value;
                persistence.SetCharacter(body, id);
                if (sunk)
                {
                    psionics.SetHolds(psion, 6);
                    var undertow = server.System<WGPsionicUndertowSystem>();
                    Assert.That(undertow.ToggleLook(body));
                    Assert.That(undertow.TrySink(body, out var refusal), refusal);
                    return;
                }

                var at = entMan.GetComponent<TransformComponent>(body).Coordinates;
                foreach (var thing in new[] { "SpaceCash100", "WGEsperCertificate" })
                {
                    psionics.SetHolds(psion, 6);
                    var item = entMan.SpawnAtPosition(thing, at);
                    Assert.That(hands.TryPickup(body, item, entMan.GetComponent<HandsComponent>(body).ActiveHand!, checkActionBlocker: false), thing);
                    Assert.That(psionics.TryCast(psion, "WGPsionicAfloat", null, null), $"{thing} didn't go up.");
                    if (entMan.HasComponent<CashComponent>(item))
                        cash = item;
                }
            });

            // The other server has room.
            await role.AsOther(() => role.Db.WGSetRoom(3, 80, "ss14://example.com:1212"));
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGCrossingCVars.Enabled, true);
                crossing.AskNow();
            });
            await Until(pair, () => crossing.Open, "The other server has no room.");
            Assert.That(sunk
                ? server.System<WGPsionicUndertowSystem>().IsSunk(body)
                : server.System<WGPsionicAfloatSystem>().Floating(body).Count == 2, "It was over before they left.");
            var left = false;
            await role.Run(async () => left = await crossing.Leave(body, Planet));
            Assert.That(left, "They couldn't leave.");
            Assert.That(entMan.Deleted(body), "They are still here.");
            if (!sunk)
            {
                Assert.That(entMan.EntityExists(cash), "Money went over that nobody looked through, as it was in the air.");
                Assert.That(entMan.HasComponent<WGPsionicFloatingComponent>(cash), Is.False);
                Assert.That(Cards(), Is.Zero, "Their certificate stayed behind.");
            }

            Assert.That((await db.GetPsionAsync(id))?.Rank, Is.EqualTo(6), "They left without being saved.");
            await CloseWindow(pair);

            var place = await pair.CreateTestMap();
            await server.WaitPost(() =>
            {
                server.System<CrossingPlaceSystem>().Where = place.GridCoords;
                entMan.EventBus.RaiseEvent(EventSource.Local, new PlayerBeforeSpawnEvent(pair.Player!, new HumanoidCharacterProfile(), null, true, EntityUid.Invalid));
            });
            await Until(pair, () => pair.Player!.AttachedEntity is { } back && entMan.TryGetComponent<WGPsionicCharacterComponent>(back, out var character) && character.Loaded,
                "They never came back.");
            Task? write = null;
            await server.WaitAssertion(() =>
            {
                body = pair.Player!.AttachedEntity!.Value;
                var psion = entMan.GetComponent<WGPsionComponent>(body);
                Assert.That((psion.Rank, psion.Primary?.Id), Is.EqualTo((6, "WGPsionicKinesis")));
                Assert.That(entMan.HasComponent<WGPsionicSunkComponent>(body) || entMan.HasComponent<WGPsionicLookingComponent>(body), Is.False, "They are still under.");
                Assert.That(!entMan.TryGetComponent<VisibilityComponent>(body, out var seen) || seen.Layer == 1, "Nobody can see them.");
                Assert.That(Cards(), Is.EqualTo(sunk ? 0 : 1));
                AssertButtons(entMan, body);
                psionics.SetAstral(new Entity<WGPsionComponent>(body, psion), true);
                write = persistence.Save(body);
            });
            Assert.That(write, Is.Not.Null, "Nothing of theirs is written any more.");
            await write!;
            Assert.That((await db.GetPsionAsync(id))?.Astral, Is.True);

            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGCrossingCVars.Enabled, false);
                server.System<CrossingPlaceSystem>().Where = null;
            });
            await db.DeletePsionAsync(id);

            int Cards() => entMan.EntityQuery<WGEsperCertificateComponent>(true).Count();
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Waits by the real clock, as the crossing goes by that.</summary>
    private static async Task Until(TestPair pair, Func<bool> done, string what)
    {
        for (var i = 0; i < 1200 && !done(); i++)
        {
            await pair.RunTicksSync(5);
            await Task.Delay(50);
        }

        Assert.That(done(), what);
    }

    /// <summary>A test has no launcher that could start the game again, so a window says where to go.</summary>
    private static async Task CloseWindow(TestPair pair)
    {
        await pair.RunTicksSync(15);
        await pair.Client.WaitPost(() =>
        {
            var title = pair.Client.ResolveDependency<ILocalizationManager>().GetString("wg-crossing-title");
            foreach (var window in pair.Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<FancyWindow>().Where(window => window.Title == title).ToList())
            {
                window.Close();
            }
        });
    }

    private static void AssertButtons(IEntityManager entMan, EntityUid body)
    {
        var twice = entMan.System<SharedActionsSystem>().GetActions(body).GroupBy(action => entMan.GetComponent<MetaDataComponent>(action.Id).EntityPrototype?.ID)
            .Where(group => group.Count() > 1 && group.Key?.Contains("Psionic") == true).Select(group => group.Key);
        Assert.That(twice, Is.Empty, "They have these buttons twice.");
    }
}
