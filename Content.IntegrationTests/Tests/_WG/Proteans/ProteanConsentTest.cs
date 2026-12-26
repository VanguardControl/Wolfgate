using System.Linq;
using Content.Client._WG.Wolfmed.Life;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.Genitals;
using Content.Server._WG.MeridianTraits.Hemophage;
using Content.Server._WG.Proteans;
using Content.Server.Body.Systems;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Events;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared._WG.Proteans;
using Content.Shared.Damage.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>
/// A body a Protean drives belongs to nobody who can answer for it: consent checks say no, its own player's settings stay
/// the ones on it, and nobody is asked anything through it. A Protean focused on its pet keeps its settings on its body.
/// </summary>
[TestFixture]
[TestOf(typeof(GenitalConsentSystem))]
public sealed class ProteanConsentTest
{
    private const string Protean = "MobWGProtean";

    /// <summary>Spawns an adult Protean with a full load of mass and a mind of its own, or the test player's.</summary>
    private static async Task<EntityUid> SpawnProtean(Pair.TestPair pair, EntityCoordinates coords, bool played = false)
    {
        var server = pair.Server;
        var entities = server.EntMan;
        var minds = entities.System<SharedMindSystem>();
        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            if (played)
                minds.WipeMind(pair.Player!.ContentData()?.Mind);
            mob = entities.SpawnAttachedTo(Protean, coords);
            entities.GetComponent<HumanoidAppearanceComponent>(mob).Age = 30;
            entities.System<SharedGodmodeSystem>().EnableGodmode(mob);
            minds.TransferTo(minds.CreateMind(played ? pair.Player!.UserId : null, "Protean").Owner, mob);
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => entities.System<WGNanomassSystem>().SetMass(mob, 100f));
        return mob;
    }

    /// <summary>Puts the Protean on the host and has it drive them, as if they had lent their body.</summary>
    private static void Drive(IEntityManager entities, EntityUid mob, EntityUid host)
    {
        var worn = entities.System<WGProteanWornSystem>();
        if (!entities.HasComponent<WGProteanWornComponent>(mob))
            Assert.That(worn.TryWear(mob, host), "the Protean wouldn't go on");
        Assert.That(worn.TryStartControl((mob, entities.GetComponent<WGProteanWornComponent>(mob)), true), "the Protean wouldn't drive");
    }

    /// <summary>With the host's player inside as a passenger, every check that needs them says no, and their own saves still land on their body.</summary>
    [Test]
    public async Task HostInsideTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var consent = entities.System<GenitalConsentSystem>();
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var host = player.Body;
        await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, StripToggle, SurgeryToggle);
        var mob = await SpawnProtean(pair, player.Map.GridCoords);
        EntityUid other = default;

        // Present and consenting: everything these settings allow.
        void AssertChecks(bool allowed)
        {
            Assert.Multiple(() =>
            {
                Assert.That(consent.HasMaster(host), "the host's settings stay on their body throughout");
                Assert.That(consent.IsActivelyPresent(host), Is.EqualTo(allowed));
                Assert.That(consent.TargetConsents(host), Is.EqualTo(allowed));
                Assert.That(consent.CanStrip(other, host), Is.EqualTo(allowed), "stripping them");
                Assert.That(consent.CanStrip(host, other), Is.EqualTo(allowed), "stripping someone with their hands");
                Assert.That(consent.CanOperate(other, host), Is.EqualTo(allowed), "operating on them");
                Assert.That(consent.CanOperate(host, host), Is.EqualTo(allowed), "the body operating on itself");
                Assert.That(consent.CanExamine(other, host), Is.EqualTo(allowed), "reading about them");
                Assert.That(consent.CanExamine(host, host), Is.EqualTo(allowed), "the body reading about itself");
            });
        }

        await server.WaitAssertion(() =>
        {
            entities.System<SharedGodmodeSystem>().EnableGodmode(host);
            other = GenitalConsentTestHelpers.SpawnPresentAdult(entities, player.Map.GridCoords);
            GrantConsent(entities, other, StripToggle);
            // The Protean reads for itself, and it allows everything too, so only the driving can refuse.
            GrantConsent(entities, mob, StripToggle, SurgeryToggle);
            AssertChecks(true);

            Drive(entities, mob, host);
            Assert.That(player.Session.AttachedEntity is { } seat && entities.HasComponent<WGProteanPassengerComponent>(seat),
                "the host's player should be inside");
            AssertChecks(false);
        });

        // The passenger turns stripping off, which reaches the body they own.
        await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle);
        await server.WaitAssertion(() =>
        {
            Assert.That(consent.HasStrictConsent(host, StripToggle), Is.False, "a passenger's save should reach their own body");
            Assert.That(entities.HasComponent<ConsentComponent>(player.Session.AttachedEntity!.Value), Is.False, "and not the seat they wait in");
        });

        await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, StripToggle, SurgeryToggle);
        await server.WaitAssertion(() =>
        {
            entities.System<WGProteanWornSystem>().EndControl(host);
            Assert.That(player.Session.AttachedEntity, Is.EqualTo(host));
            AssertChecks(true);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The Protean's player, attached to a host who has gone, doesn't make that host present, can't work their anatomy
    /// panel, is judged by their own settings and saves them on their own body.
    /// </summary>
    [Test]
    public async Task DriverTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var consent = entities.System<GenitalConsentSystem>();
        var map = await pair.CreateTestMap();
        var mob = await SpawnProtean(pair, map.GridCoords, true);
        EntityUid host = default;

        await server.WaitAssertion(() =>
        {
            host = GenitalConsentTestHelpers.SpawnPresentAdult(entities, map.GridCoords);
            entities.System<SharedGodmodeSystem>().EnableGodmode(host);
            var minds = entities.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(null, "Host").Owner, host);
            GrantConsent(entities, host, SurgeryToggle);
            entities.System<SharedHumanoidAppearanceSystem>().LoadProfile(host, MakeProfile().WithGenitals(FullProfile()));
            Drive(entities, mob, host);
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(host), "the Protean's player should be in the body");
        });

        await pair.RunTicksSync(10);
        await pair.Client.WaitPost(() => pair.Client.EntMan.RaisePredictiveEvent(new AnatomySetArousalRequestEvent(50)));
        await pair.RunTicksSync(15);
        await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, StripToggle);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<GenitalsComponent>(host).Arousal, Is.Zero, "the panel isn't the driver's to use");
                Assert.That(consent.IsActivelyPresent(host), Is.False, "an attached driver doesn't make the host present");
                Assert.That(consent.CanOperate(host, host), Is.False);
                Assert.That(entities.System<GenitalsSystem>().CanReceiveAnatomy(pair.Player, host), Is.False, "nor is the host's anatomy sent to them");
                Assert.That(consent.HasMaster(mob), "the driver's save should reach their own body");
                Assert.That(consent.HasStrictConsent(host, StripToggle), Is.False, "and not the host's");
                Assert.That(consent.HasStrictConsent(host, SurgeryToggle), "whose own settings stay");
                Assert.That(consent.ExaminerMayRead(host), "the driver reads by their own settings");
            });
        });

        await GenitalConsentTestHelpers.SetPlayerConsent(pair);
        await server.WaitAssertion(() =>
        {
            Assert.That(consent.HasMaster(host), "the host still has adult content on");
            Assert.That(consent.ExaminerMayRead(host), Is.False, "but the driver, who turned it off, reads nothing");
            entities.System<WGProteanWornSystem>().EndControl(host);
            Assert.That(consent.HasMaster(host), "the host's settings are as they left them");
            Assert.That(consent.HasMaster(mob), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A player focused on their pet counts as absent from their body, and what they save there lands on the body, not the pet.</summary>
    [Test]
    public async Task PetTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var consent = entities.System<GenitalConsentSystem>();
        var pets = entities.System<WGProteanPetSystem>();
        var map = await pair.CreateTestMap();
        var mob = await SpawnProtean(pair, map.GridCoords, true);
        EntityUid pet = default;

        await server.WaitAssertion(() =>
        {
            var comp = entities.GetComponent<WGProteanPetsComponent>(mob);
            pet = pets.TrySplit((mob, comp))!.Value;
            Assert.That(pets.TryFocus((mob, comp)));
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(pet));
        });

        await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(consent.HasMaster(mob), "the save should reach the body");
                Assert.That(entities.HasComponent<ConsentComponent>(pet), Is.False, "the pet has no settings of its own");
                Assert.That(consent.IsActivelyPresent(mob), Is.False, "nobody is in the body");
                Assert.That(consent.ExaminerMayRead(pet), "a player in their pet reads by their own settings");
            });

            pets.Unfocus((pet, entities.GetComponent<WGProteanPetComponent>(pet)));
            Assert.That(consent.IsActivelyPresent(mob), "back in the body, they are present");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A hemophage's ask to a driven body goes unanswered, and the driver can't join the Choir with it.</summary>
    [Test]
    public async Task NobodyIsAskedTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var mob = await SpawnProtean(pair, map.GridCoords, true);
        EntityUid host = default, hemophage = default;

        bool Ask()
        {
            var ask = new WGHemophageAskFeedActionEvent { Performer = hemophage, Target = host };
            entities.EventBus.RaiseLocalEvent(hemophage, ask);
            return ask.Handled;
        }

        // A pooled client may still have a window open from before.
        int Windows() => pair.Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WolfmedChoiceWindow>().Count();
        var before = 0;
        await pair.Client.WaitPost(() => before = Windows());

        await server.WaitAssertion(() =>
        {
            host = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            hemophage = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var godmode = entities.System<SharedGodmodeSystem>();
            godmode.EnableGodmode(host);
            godmode.EnableGodmode(hemophage);
            var drainer = entities.EnsureComponent<WGHemophageDrainerComponent>(hemophage);
            drainer.AskCooldown = TimeSpan.Zero;
            drainer.AskSilentMin = TimeSpan.FromSeconds(0.5);
            drainer.AskSilentMax = TimeSpan.FromSeconds(0.6);
            entities.System<BloodstreamSystem>().TryModifyBloodLevel(hemophage, -50);

            Drive(entities, mob, host);
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(host));
            Assert.That(Ask(), "the hemophage should ask");
            Assert.That(Ask(), Is.False, "one ask at a time");

            entities.EnsureComponent<WGChoirOfferComponent>(host);
            entities.EventBus.RaiseLocalEvent(host, new WGChoirAnswerEvent { Performer = host });
        });

        // A player who had been asked would have twenty seconds to answer.
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() => Assert.That(Ask(), "nobody was asked, so the silence has run out"));

        var after = 0;
        await pair.Client.WaitPost(() => after = Windows());
        Assert.That(after, Is.EqualTo(before), "the driver shouldn't be shown either question");

        await pair.CleanReturnAsync();
    }
}
