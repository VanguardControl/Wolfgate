#nullable enable
using System.Linq;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Response;
using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.Psionics.Ways;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Psionics;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>
/// Nothing built is ever an Esper, whichever way it is tried. The body decides, not the species: an Organic IPC or Synth is
/// like anyone else, and an Esper whose character is made Synthetic keeps a gift that sleeps until they are flesh again.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPsionicBodyHooks))]
public sealed class WGPsionicSyntheticTest
{
    private const string Hush = "WGPsionicHush";
    private const string Stasis = "WGPsionicStasis";
    private static readonly string[] MachineSpecies = { "IPC", "Synth" };

    private static EntityUid Person(IEntityManager entMan, string species, WGBiotype biotype, EntityCoordinates at)
    {
        var body = entMan.SpawnAttachedTo($"Mob{species}", at);
        Load(entMan, body, species, biotype);
        return body;
    }

    private static void Load(IEntityManager entMan, EntityUid body, string species, WGBiotype biotype)
    {
        entMan.System<SharedHumanoidAppearanceSystem>()
            .LoadProfile(body, HumanoidCharacterProfile.DefaultWithSpecies(species).WithBiotype(biotype));
    }

    [Test]
    public async Task NothingMakesAMachineAnEsper()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var hooks = server.System<WGPsionicBodyHooks>();
        var psionics = server.System<WGPsionicsSystem>();
        var persistence = server.System<WGPsionicPersistenceSystem>();

        await server.WaitAssertion(() =>
        {
            var machines = new[] { "BorgChassisGeneric", "PositronicBrain", "PersonalAI", "MobMedibot" }
                .Select(id => (Name: id, Body: entMan.SpawnAttachedTo(id, map.GridCoords)))
                .Concat(MachineSpecies.Select(id => (Name: $"a {id} as it comes", Body: entMan.SpawnAttachedTo($"Mob{id}", map.GridCoords))))
                .Concat(MachineSpecies.Select(id => (Name: $"a Synthetic {id}", Body: Person(entMan, id, WGBiotype.Synthetic, map.GridCoords))))
                .Concat(MachineSpecies.Select(id => (Name: $"a default {id}", Body: Person(entMan, id, WGBiotype.Default, map.GridCoords))))
                .Append((Name: "a Synthetic human", Body: Person(entMan, "Human", WGBiotype.Synthetic, map.GridCoords)))
                .ToList();

            Assert.Multiple(() =>
            {
                foreach (var (name, body) in machines)
                {
                    Assert.That(hooks.IsMachine(body), $"{name} passes for flesh.");
                    Assert.That(psionics.MakePsion(body, 6, Hush, Stasis), Is.Null, $"{name} was made an Esper.");
                    Assert.That(server.System<WGPsionicWaysSystem>().TryWake(body, "a test"), Is.False, $"{name} was woken.");
                    Assert.That(server.System<WGPsionicShrineSystem>().Awaken(body), Is.False, $"{name} was given an awakening.");
                    Assert.That(server.System<WGFieldResponseSystem>().Offer(body, "a test"), Is.False, $"Offered latency to {name}.");
                    server.System<WGFieldResponseSystem>().OfferAnswered(body, true);
                    Assert.That(persistence.Apply(body, new WolfgatePsion { ProfileId = 1, Rank = 6, PrimaryDiscipline = Hush, Colour = "#6FB6FFFF" }), Is.Null,
                        $"a record made {name} an Esper.");
                    Assert.That(entMan.HasComponent<WGPsionComponent>(body), Is.False, $"{name} is an Esper.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnOrganicIpcOrSynthIsLikeAnyoneElse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var hooks = server.System<WGPsionicBodyHooks>();
        var psionics = server.System<WGPsionicsSystem>();

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var powers = psionics.MakePsion(human, 6, Hush, Stasis)!.Value.Comp.Powers;
            foreach (var species in MachineSpecies)
            {
                var body = Person(entMan, species, WGBiotype.Organic, map.GridCoords);
                Assert.That(hooks.IsMachine(body), Is.False, species);
                Assert.That(hooks.HasChrome(body), Is.False, $"an Organic {species} counts as full of augments.");
                Assert.That(server.System<WGPsionicWaysSystem>().TryWake(body, "a test"), $"an Organic {species} can't wake.");
                var psion = psionics.MakePsion(body, 6, Hush, Stasis)!.Value;
                Assert.That(psion.Comp.Powers, Is.EquivalentTo(powers), species);
                psionics.SetHolds(psion, 6);
                var somebody = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                Assert.That(psionics.TryCast(psion, "WGPsionicHush", somebody, null), $"nothing answers an Organic {species}.");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AGiftSleepsInAMachineAndComesBackWithTheFlesh()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var psionics = server.System<WGPsionicsSystem>();

        await server.WaitAssertion(() =>
        {
            var body = Person(entMan, "Synth", WGBiotype.Organic, map.GridCoords);
            var psion = psionics.MakePsion(body, 4, Hush, Stasis)!.Value;
            psionics.SetHolds(psion, 3);
            psion.Comp.Colour = Robust.Shared.Maths.Color.FromHex("#FF8800");

            // The same person in a new body, as a scrambled genome gives them.
            Load(entMan, body, "Synth", WGBiotype.Default);
            Assert.That(entMan.HasComponent<WGPsionComponent>(body), Is.False, "a gift went on working in a machine.");

            Load(entMan, body, "Synth", WGBiotype.Synthetic);
            Assert.That(entMan.HasComponent<WGPsionComponent>(body), Is.False);

            Load(entMan, body, "Synth", WGBiotype.Organic);
            Assert.That(entMan.TryGetComponent<WGPsionComponent>(body, out var back), "a gift was lost to a machine's body.");
            Assert.Multiple(() =>
            {
                Assert.That(back!.Rank, Is.EqualTo(4));
                Assert.That((back.Primary?.Id, back.Secondary?.Id), Is.EqualTo((Hush, Stasis)));
                Assert.That(back.Colour, Is.EqualTo(Robust.Shared.Maths.Color.FromHex("#FF8800")));
                Assert.That(back.Practice, Is.Empty, "a gift that slept has to be learned again.");
                Assert.That(entMan.HasComponent<WGPsionicAwaitedComponent>(body), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The whole way in, as a player has it: their character is an Esper, they set it to Synthetic, and later back.</summary>
    [Test]
    public async Task ASavedEsperMadeSyntheticKeepsTheirRecord()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var db = server.ResolveDependency<IServerDbManager>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var map = await pair.CreateTestMap();
        var session = pair.Player!;
        var user = session.UserId;
        var character = HumanoidCharacterProfile.DefaultWithSpecies("Synth");
        EntityUid station = default;
        await server.WaitPost(() => station = entMan.SpawnAttachedTo(null, map.GridCoords));

        async Task<EntityUid> Join(WGBiotype biotype)
        {
            Task? saving = null;
            await server.WaitPost(() => saving = prefs.SetProfile(user, 0, character.WithBiotype(biotype)));
            await PoolManager.WaitUntil(server, () => saving!.IsCompleted, maxTicks: 300);
            EntityUid body = default;
            await server.WaitPost(() =>
            {
                var profile = (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[0];
                Assert.That(profile.Biotype, Is.EqualTo(biotype));
                body = entMan.SpawnAttachedTo("MobSynth", map.GridCoords);
                entMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(body, profile);
                var minds = entMan.System<SharedMindSystem>();
                minds.TransferTo(minds.GetOrCreateMind(user), body);
                entMan.EventBus.RaiseLocalEvent(body, new PlayerSpawnCompleteEvent(body, session, null, false, true, 1, station, profile), true);
            });
            await PoolManager.WaitUntil(server, () => entMan.TryGetComponent<WGPsionicCharacterComponent>(body, out var read) && read.Loaded, maxTicks: 300);
            return body;
        }

        var first = await Join(WGBiotype.Organic);
        var profileId = 0;
        Task? writing = null;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionComponent>(first), Is.False);
            server.System<WGPsionicsSystem>().MakePsion(first, 5, Hush, Stasis);
            profileId = entMan.GetComponent<WGPsionicCharacterComponent>(first).ProfileId;
            writing = server.System<WGPsionicPersistenceSystem>().Save(first);
        });
        await PoolManager.WaitUntil(server, () => writing!.IsCompleted, maxTicks: 300);

        var second = await Join(WGBiotype.Synthetic);
        await pair.RunSeconds(35f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionComponent>(second), Is.False, "a saved Esper joined as a machine with every power.");
            Assert.That(entMan.GetComponent<WGPsionicAwaitedComponent>(second).Told, "nobody told them where their gift went.");
        });
        Assert.That((await db.GetPsionAsync(profileId))?.Rank, Is.EqualTo(5), "a round as a machine cost them their record.");

        var third = await Join(WGBiotype.Organic);
        await server.WaitAssertion(() =>
        {
            var psion = entMan.GetComponent<WGPsionComponent>(third);
            Assert.That((psion.Rank, psion.Primary?.Id, psion.Secondary?.Id, psion.Practice.Count), Is.EqualTo((5, Hush, Stasis, 0)));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ASyntheticCharacterCantHaveAStillMind()
    {
        await using var pair = await PoolManager.GetServerClient();
        var trait = pair.Server.ProtoMan.Index<TraitPrototype>("WGStillMind");
        Assert.That(trait.BiotypeBlacklist, Is.EquivalentTo(new[] { WGBiotype.Synthetic }));
        await pair.CleanReturnAsync();
    }
}
