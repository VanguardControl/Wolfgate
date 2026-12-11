#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.Lobby;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Proteans;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Client.State;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>
/// Buying a kept suit: a creator save pays for the harness and its plates once and sells them back for half; only an
/// owner can pick its loadout, judges never can; spawning puts on the bought plate and saved modules; a harness held
/// safely at round end keeps its modules, one held by someone else becomes theirs; repeated starvation and freeing end
/// the purchase; and the profile keeps it through the database.
/// </summary>
[TestFixture]
[TestOf(typeof(WGKeptSuitSystem))]
public sealed class ProteanKeptShopTest
{
    private const string Harness = "WGKeptHarness";
    private const string Generic = "WGLoadoutKeptHarness";
    private const string VoltaLoadout = "WGLoadoutKeptHarnessVolta";
    private const string Flashlight = "ModsuitModuleFlashlight";
    private const string Gps = "ModsuitModuleGps";
    private static readonly ProtoId<ModPatternPrototype> Engineer = "WGPatternEngineer";
    private static readonly ProtoId<ModPatternPrototype> Volta = "WGPatternVolta";
    private static readonly string[] JudgeRoles = { "JobSecurityGuard", "JobStationRepresentative" };

    /// <summary>A suit owned with the given plates, as the server stores it.</summary>
    private static WGKeptSuit Owned(params ProtoId<ModPatternPrototype>[] plates)
    {
        return new WGKeptSuit { Owned = true, OwnedPlates = plates.ToList() }.AsOwned();
    }

    private static HumanoidCharacterProfile Human() => HumanoidCharacterProfile.DefaultWithSpecies("Human");

    /// <summary>Starts a write on the server thread and ticks until it finishes.</summary>
    private static async Task Run(TestPair pair, Func<Task?> write)
    {
        Task? task = null;
        await pair.Server.WaitPost(() => task = write());
        if (task == null)
            return;

        await PoolManager.WaitUntil(pair.Server, () => task.IsCompleted, maxTicks: 300);
        Assert.That(task.IsCompletedSuccessfully, $"The write failed: {task.Exception}");
    }

    /// <summary>A pair with the client in the lobby, and its player's id.</summary>
    private static async Task<(TestPair Pair, NetUserId User)> Lobby()
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var states = pair.Client.ResolveDependency<IStateManager>();
        await pair.RunTicksSync(1);
        await PoolManager.WaitUntil(pair.Client, () => states.CurrentState is LobbyState, 600);
        return (pair, pair.Client.ResolveDependency<IClientNetManager>().ServerChannel!.UserId);
    }

    /// <summary>The proto ids of the removable modules in a kept harness.</summary>
    private static List<string> Modules(IEntityManager entities, EntityUid harness)
    {
        return entities.System<WGProteanKeptSystem>().GetModules(harness)
            .Select(m => entities.GetComponent<MetaDataComponent>(m).EntityPrototype!.ID)
            .ToList();
    }

    private static void Fit(IEntityManager entities, EntityUid harness, string module)
    {
        var uid = entities.SpawnEntity(module, entities.GetComponent<TransformComponent>(harness).Coordinates);
        Assert.That(entities.System<ModSuitSystem>().TryFitModule((harness, entities.GetComponent<ModSuitComponent>(harness)), uid),
            $"{module} should fit the harness");
    }

    /// <summary>A creator save buys once, drops what the bank can't cover, ignores forged ownership and sells back for half.</summary>
    [Test]
    public async Task BuyTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var proto = server.ProtoMan;
        const int slot = 0;

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[slot];

        var start = Human().WithBankBalance(2_000_000);
        await Run(pair, () => prefs.SetProfile(userId, slot, start));

        // The harness and the engineer plate: 800,000 and 150,000.
        var want = new WGKeptSuit { Wanted = true, Plates = { Engineer }, Plate = Engineer };
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithKeptSuit(want), authoritative: false));
        await server.WaitAssertion(() =>
        {
            var suit = Stored().KeptSuit;
            Assert.That(Stored().BankBalance, Is.EqualTo(1_050_000));
            Assert.That(suit.Owned, "the harness should be bought");
            Assert.That(suit.OwnedPlates, Is.EqualTo(new[] { Engineer }));
            Assert.That(suit.Plate, Is.EqualTo(Engineer));
        });

        // A copy from before the purchase, and the settled one, are not charged again.
        await Run(pair, () => prefs.SetProfile(userId, slot, start.WithKeptSuit(want), authoritative: false));
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored(), authoritative: false));
        await server.WaitAssertion(() => Assert.That(Stored().BankBalance, Is.EqualTo(1_050_000), "the suit was charged twice"));

        // A client can't grant itself a plate.
        var forged = Stored().KeptSuit.Clone();
        forged.OwnedPlates.Add(Volta);
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithKeptSuit(forged), authoritative: false));
        await server.WaitAssertion(() => Assert.That(Stored().KeptSuit.OwnedPlates, Is.EqualTo(new[] { Engineer })));

        // A plate the bank can't cover is dropped.
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithBankBalance(100_000)));
        var dear = Stored().KeptSuit.Clone();
        dear.Plates.Add(Volta);
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithKeptSuit(dear), authoritative: false));
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BankBalance, Is.EqualTo(100_000));
            Assert.That(Stored().KeptSuit.OwnedPlates, Is.EqualTo(new[] { Engineer }));
        });

        // Taking the plate off pays back half, then the harness half of its price.
        var lessPlate = Stored().KeptSuit.Clone();
        lessPlate.Plates.Clear();
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithKeptSuit(lessPlate), authoritative: false));
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BankBalance, Is.EqualTo(175_000));
            Assert.That(Stored().KeptSuit.OwnedPlates, Is.Empty);
            Assert.That(Stored().KeptSuit.Plate, Is.Null, "the starting plate went with it");
        });
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithKeptSuit(new WGKeptSuit()), authoritative: false));
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BankBalance, Is.EqualTo(575_000));
            Assert.That(Stored().KeptSuit.Owned, Is.False);
        });

        // Picking the loadout with a purchase the bank can't cover: both are dropped.
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithBankBalance(0)));
        HumanoidCharacterProfile picked = default!;
        await server.WaitPost(() =>
        {
            var session = server.ResolveDependency<IPlayerManager>().GetSessionById(userId);
            var asking = Stored().WithKeptSuit(new WGKeptSuit { Wanted = true });
            var role = new RoleLoadout("JobContractor");
            role.SetDefault(asking, session, proto, force: true);
            role.AddLoadout("MercenaryBackpack", Generic, proto);
            picked = asking.WithLoadout(role);
        });
        await Run(pair, () => prefs.SetProfile(userId, slot, picked, authoritative: false));
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().KeptSuit.Owned, Is.False);
            var role = Stored().Loadouts["JobContractor"];
            Assert.That(role.SelectedLoadouts.Values.SelectMany(l => l).Any(l => l.Prototype == Generic), Is.False,
                "a loadout bringing a suit that wasn't bought should be dropped");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Only an owner may pick the kept harness, a faction plate's only with that plate, and judges never list it.</summary>
    [Test]
    public async Task LoadoutGateTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var collection = server.ResolveDependency<IDependencyCollection>();

        await server.WaitAssertion(() =>
        {
            var role = new RoleLoadout("JobTsfEngineer");
            bool Valid(HumanoidCharacterProfile profile, string loadout) => role.IsValid(profile, null, loadout, collection, out _);

            var protean = HumanoidCharacterProfile.DefaultWithSpecies(WGProteanSystem.Species).WithKeptSuit(Owned());
            Assert.Multiple(() =>
            {
                Assert.That(Valid(Human(), Generic), Is.False, "a character that owns none can't bring one");
                Assert.That(Valid(Human().WithKeptSuit(Owned()), Generic), "an owner should bring one");
                Assert.That(Valid(Human().WithKeptSuit(Owned()), VoltaLoadout), Is.False, "the Volta loadout needs the Volta plate");
                Assert.That(Valid(Human().WithKeptSuit(Owned(Volta)), VoltaLoadout), "an owner of the Volta plate should bring it");
                Assert.That(Valid(protean, Generic), Is.False, "a Protean grows its own");
            });

            // Every loadout a role can pick, through its groups and their subgroups.
            HashSet<string> Listed(RoleLoadoutPrototype roleProto)
            {
                var listed = new HashSet<string>();
                foreach (var groupId in roleProto.Groups)
                {
                    if (!proto.TryIndex(groupId, out var group))
                        continue;

                    listed.UnionWith(group.Loadouts.Select(l => l.Id));
                    foreach (var sub in group.Subgroups.Where(s => proto.HasIndex(s)))
                        listed.UnionWith(proto.Index(sub).Loadouts.Select(l => l.Id));
                }

                return listed;
            }

            bool Kept(string id) => proto.TryIndex<LoadoutPrototype>(id, out var loadout) && loadout.Effects.OfType<WGOwnsKeptSuitLoadoutEffect>().Any();

            var shop = proto.Index(WGKeptSuitRules.Shop);
            var roles = proto.EnumeratePrototypes<RoleLoadoutPrototype>().ToDictionary(r => r.ID, Listed);
            Assert.Multiple(() =>
            {
                foreach (var judge in JudgeRoles)
                {
                    Assert.That(roles.ContainsKey(judge), $"{judge} should exist");
                    Assert.That(roles.GetValueOrDefault(judge)?.Where(Kept), Is.Empty, $"{judge} is a judge and must never list the kept suit");
                }

                Assert.That(roles.Values.Any(r => r.Contains(Generic)), "some role should list the kept harness");
                Assert.That(proto.Index<LoadoutGroupPrototype>("ContractorBackpack").Loadouts.Where(l => Kept(l.Id)).Select(l => l.Id),
                    Is.EquivalentTo(new[] { Generic }), "the civilian back group lists no faction plate");

                foreach (var offer in shop.Plates.Where(o => o.Faction != null))
                {
                    var loadouts = proto.EnumeratePrototypes<LoadoutPrototype>()
                        .Where(l => l.Effects.OfType<WGOwnsKeptSuitLoadoutEffect>().Any(e => e.Plate == offer.Pattern))
                        .Select(l => l.ID)
                        .ToList();
                    Assert.That(loadouts, Is.Not.Empty, $"{offer.Pattern} is sold but no loadout brings it");
                    Assert.That(roles.Values.Any(r => loadouts.Any(r.Contains)), $"no role lists a loadout for {offer.Pattern}");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Spawning fits the bought plate, the role's faction plate, the saved modules and the neglect count.</summary>
    [Test]
    public async Task SpawnTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var proto = server.ProtoMan;
        var map = await pair.CreateTestMap();
        var kept = entities.System<WGKeptSuitSystem>();
        var inventory = entities.System<InventorySystem>();
        var owner = new WGKeptSuitOwner(new NetUserId(Guid.NewGuid()), 0);

        EntityUid Wear(EntityCoordinates coords)
        {
            var mob = entities.SpawnEntity("MobHuman", coords);
            var harness = entities.SpawnEntity(Harness, coords);
            Assert.That(inventory.TryEquip(mob, harness, "back", silent: true, force: true));
            return mob;
        }

        EntityUid Back(EntityUid mob) => inventory.TryGetSlotEntity(mob, "back", out var back) ? back.Value : EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            var suit = Owned(Engineer, Volta);
            suit.Plate = Engineer;
            suit.Modules = new List<EntProtoId> { Flashlight, Gps };
            suit.Neglect = 1;
            var profile = Human().WithKeptSuit(suit);

            var mob = Wear(map.GridCoords);
            kept.OnSpawned(mob, owner, EntityUid.Invalid, profile, "Contractor");
            var harness = Back(mob);
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<ModSuitComponent>(harness).Pattern, Is.EqualTo(Engineer), "the starting plate");
                Assert.That(Modules(entities, harness), Is.EquivalentTo(new[] { Flashlight, Gps }), "the saved modules");
                Assert.That(entities.GetComponent<WGProteanKeptHarnessComponent>(harness).NeglectCollapses, Is.EqualTo(1));
                Assert.That(entities.GetComponent<WGKeptSuitOwnerComponent>(harness).Buyer, Is.EqualTo(owner));
            });

            // A TSF engineer who picked the Volta loadout wears the Volta plate, and last life's harness is let go.
            var role = new RoleLoadout("JobTsfEngineer");
            role.SetDefault(profile, null, proto, force: true);
            role.AddLoadout("TsfmcEngiModsuit", VoltaLoadout, proto);
            var second = Wear(map.GridCoords);
            kept.OnSpawned(second, owner, EntityUid.Invalid, profile.WithLoadout(role), "TsfEngineer");
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<ModSuitComponent>(Back(second)).Pattern, Is.EqualTo(Volta));
                Assert.That(entities.GetComponent<WGKeptSuitOwnerComponent>(harness).Buyer, Is.Null,
                    "an earlier life's harness is no longer the buyer's to lose");
            });

            // A character that owns none loses the harness.
            var thief = Wear(map.GridCoords);
            var unowned = Back(thief);
            kept.OnSpawned(thief, owner, EntityUid.Invalid, Human(), "Contractor");
            Assert.That(entities.IsQueuedForDeletion(unowned) || entities.Deleted(unowned));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The modules are saved if the buyer ends the round with it, alive; not if dead, or if it was left behind.</summary>
    [Test]
    public async Task RoundEndTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var entities = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var kept = entities.System<WGKeptSuitSystem>();
        var minds = entities.System<SharedMindSystem>();
        var inventory = entities.System<InventorySystem>();
        var mobState = entities.System<MobStateSystem>();
        var map = await pair.CreateTestMap();
        const int slot = 0;
        var owner = new WGKeptSuitOwner(userId, slot);

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[slot];

        await Run(pair, () => prefs.SetProfile(userId, slot, Human().WithKeptSuit(Owned())));
        EntityUid mob = default, mind = default, harness = default;
        await server.WaitPost(() =>
        {
            mob = entities.SpawnEntity("MobHuman", map.GridCoords);
            mind = minds.CreateMind(userId).Owner;
            minds.TransferTo(mind, mob);
            harness = entities.SpawnEntity(Harness, map.GridCoords);
            Assert.That(inventory.TryEquip(mob, harness, "back", silent: true, force: true));
            kept.OnSpawned(mob, owner, mind, Stored(), null);
            Fit(entities, harness, Flashlight);
        });

        // Alive in its own body: the module is saved.
        await Run(pair, () => kept.SaveAllAtRoundEnd());
        await server.WaitAssertion(() =>
            Assert.That(Stored().KeptSuit.Modules.Select(m => m.Id), Is.EqualTo(new[] { Flashlight })));

        // Dead at the end: nothing changes.
        await server.WaitPost(() =>
        {
            Fit(entities, harness, Gps);
            mobState.ChangeMobState(mob, MobState.Dead);
        });
        await Run(pair, () => kept.SaveAllAtRoundEnd());
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().KeptSuit.Modules.Select(m => m.Id), Is.EqualTo(new[] { Flashlight }), "a dead buyer's modules were saved");
            Assert.That(Stored().KeptSuit.Owned, "dying doesn't lose the purchase");
        });

        // Alive again but the harness left on the floor: nothing changes.
        await server.WaitPost(() =>
        {
            mobState.ChangeMobState(mob, MobState.Alive);
            Assert.That(inventory.TryUnequip(mob, "back", silent: true, force: true));
        });
        await Run(pair, () => kept.SaveAllAtRoundEnd());
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().KeptSuit.Modules.Select(m => m.Id), Is.EqualTo(new[] { Flashlight }), "a harness left behind was saved");
            Assert.That(Stored().KeptSuit.Owned);
        });

        await server.WaitPost(() =>
        {
            minds.WipeMind(mind);
            entities.DeleteEntity(mob);
            entities.DeleteEntity(harness);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever holds it safely at round end owns it, with its plate and modules; the buyer loses it.</summary>
    [Test]
    public async Task TheftTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var entities = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var kept = entities.System<WGKeptSuitSystem>();
        var minds = entities.System<SharedMindSystem>();
        var inventory = entities.System<InventorySystem>();
        var map = await pair.CreateTestMap();
        const int slot = 0;
        var thiefOwner = new WGKeptSuitOwner(userId, slot);
        // The buyer has left: their profile is only in the database.
        var buyerUser = new NetUserId(Guid.NewGuid());
        var buyer = new WGKeptSuitOwner(buyerUser, 0);

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[slot];

        var bought = Owned(Engineer);
        bought.Plate = Engineer;
        var buyerProfile = Human().WithKeptSuit(bought);
        await db.InitPrefsAsync(buyerUser, buyerProfile, default);
        await Run(pair, () => prefs.SetProfile(userId, slot, Human()));

        EntityUid thief = default, thiefMind = default, harness = default;
        await server.WaitPost(() =>
        {
            harness = entities.SpawnEntity(Harness, map.GridCoords);
            kept.Outfit(harness, buyer, buyerProfile, null);

            thief = entities.SpawnEntity("MobHuman", map.GridCoords);
            thiefMind = minds.CreateMind(userId).Owner;
            minds.TransferTo(thiefMind, thief);
            kept.OnSpawned(thief, thiefOwner, thiefMind, Stored(), null);
            Assert.That(inventory.TryEquip(thief, harness, "back", silent: true, force: true));
            Fit(entities, harness, Gps);
        });

        await Run(pair, () => kept.SaveAllAtRoundEnd());
        var buyerPrefs = await db.GetPlayerPreferencesAsync(buyerUser, default);
        var lost = ((HumanoidCharacterProfile) buyerPrefs!.Characters[0]).KeptSuit;
        await server.WaitAssertion(() =>
        {
            var taken = Stored().KeptSuit;
            Assert.Multiple(() =>
            {
                Assert.That(lost.Owned, Is.False, "the buyer should lose a suit someone else ended the round with");
                Assert.That(taken.Owned, "the thief should own it");
                Assert.That(taken.OwnedPlates, Is.EqualTo(new[] { Engineer }), "with the plate it wore");
                Assert.That(taken.Plate, Is.EqualTo(Engineer));
                Assert.That(taken.Modules.Select(m => m.Id), Is.EqualTo(new[] { Gps }), "and the modules in it");
                Assert.That(entities.GetComponent<WGKeptSuitOwnerComponent>(harness).Buyer, Is.EqualTo(thiefOwner));
            });

            minds.WipeMind(thiefMind);
            entities.DeleteEntity(thief);
            entities.DeleteEntity(harness);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Each starvation counts on the buyer's profile, and the count reaching the limit lapses the purchase.</summary>
    [Test]
    public async Task NeglectTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var entities = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var kept = entities.System<WGKeptSuitSystem>();
        var nanomass = entities.System<WGNanomassSystem>();
        var map = await pair.CreateTestMap();
        const int slot = 0;
        var owner = new WGKeptSuitOwner(userId, slot);
        var limit = server.ProtoMan.Index(WGKeptSuitRules.Shop).NeglectLapse;

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[slot];

        // Spawns a harness for the stored profile and starves its Protean.
        async Task<EntityUid> Starve()
        {
            EntityUid harness = default;
            await server.WaitPost(() =>
            {
                harness = entities.SpawnEntity(Harness, map.GridCoords);
                kept.Outfit(harness, owner, Stored(), null);
                nanomass.SetMass(entities.GetComponent<WGProteanHarnessComponent>(harness).Protean!.Value, 0f);
            });
            return harness;
        }

        await Run(pair, () => prefs.SetProfile(userId, slot, Human().WithKeptSuit(Owned())));
        var first = await Starve();
        await PoolManager.WaitUntil(server, () => Stored().KeptSuit.Neglect == 1, maxTicks: 600);
        await server.WaitAssertion(() => Assert.That(Stored().KeptSuit.Owned, "one starvation is not enough to lapse"));

        var near = Owned();
        near.Neglect = limit - 1;
        await Run(pair, () => prefs.SetProfile(userId, slot, Human().WithKeptSuit(near)));
        var second = await Starve();
        await PoolManager.WaitUntil(server, () => !Stored().KeptSuit.Owned, maxTicks: 600);
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().KeptSuit.Owned, Is.False, $"starving {limit} times should lapse the purchase");
            Assert.That(entities.GetComponent<WGProteanKeptHarnessComponent>(second).NeglectCollapses, Is.EqualTo(limit));
            Assert.That(entities.GetComponent<WGKeptSuitOwnerComponent>(second).Buyer, Is.Null);
            entities.DeleteEntity(first);
            entities.DeleteEntity(second);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A freed kept Protean takes the purchase with it.</summary>
    [Test]
    public async Task FreedTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var entities = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var kept = entities.System<WGKeptSuitSystem>();
        var keptProteans = entities.System<WGProteanKeptSystem>();
        var nanomass = entities.System<WGNanomassSystem>();
        var map = await pair.CreateTestMap();
        const int slot = 0;

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[slot];

        await Run(pair, () => prefs.SetProfile(userId, slot, Human().WithKeptSuit(Owned())));
        EntityUid harness = default, protean = default;
        await server.WaitPost(() =>
        {
            harness = entities.SpawnEntity(Harness, map.GridCoords);
            protean = entities.SpawnEntity("MobWGProtean", map.GridCoords);
            kept.Outfit(harness, new WGKeptSuitOwner(userId, slot), Stored(), null);
            nanomass.SetMass(entities.GetComponent<WGProteanHarnessComponent>(harness).Protean!.Value, 0f);
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
            Assert.That(keptProteans.TryFree((harness, entities.GetComponent<WGProteanKeptHarnessComponent>(harness)), protean),
                "a collapsed kept Protean nobody wears should come free"));
        await PoolManager.WaitUntil(server, () => !Stored().KeptSuit.Owned, maxTicks: 600);
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().KeptSuit.Owned, Is.False, "freeing it should end the purchase");
            Assert.That(Stored().KeptSuit.OwnedPlates, Is.Empty);
            entities.DeleteEntity(harness);
            entities.DeleteEntity(protean);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The profile keeps, copies, validates and saves the kept suit.</summary>
    [Test]
    public async Task ProfileTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var db = GetDb(server);
        var user = new NetUserId(Guid.NewGuid());
        HumanoidCharacterProfile picked = default!;

        await server.WaitAssertion(() =>
        {
            HumanoidCharacterProfile Valid(HumanoidCharacterProfile profile)
            {
                return (HumanoidCharacterProfile) profile.Validated(pair.Player!, IoCManager.Instance!);
            }

            var suit = Owned(Engineer, Volta);
            suit.Plate = Engineer;
            suit.Modules = new List<EntProtoId> { Flashlight };
            suit.Neglect = 2;
            picked = Valid(Human().WithKeptSuit(suit));

            // Not a static field: the YAML linter checks static prototype ids.
            var unknown = new ProtoId<ModPatternPrototype>("WGPatternDoesNotExist");
            var withUnknown = suit.Clone();
            withUnknown.Plates.Add(unknown);
            var factionStart = suit.Clone();
            factionStart.Plate = Volta;

            Assert.Multiple(() =>
            {
                Assert.That(Human().KeptSuit, Is.EqualTo(new WGKeptSuit()), "a new character owns none");
                Assert.That(picked.KeptSuit, Is.EqualTo(suit), "validation changed a valid suit");
                Assert.That(picked.Clone().KeptSuit, Is.EqualTo(suit), "copies drop the suit");
                Assert.That(picked.Clone().KeptSuit, Is.Not.SameAs(picked.KeptSuit), "copies share the suit");
                Assert.That(picked.MemberwiseEquals(picked.Clone()), Is.True);
                Assert.That(picked.Clone().GetHashCode(), Is.EqualTo(picked.GetHashCode()));
                Assert.That(picked.MemberwiseEquals(picked.WithKeptSuit(new WGKeptSuit())), Is.False);
                Assert.That(Valid(Human().WithKeptSuit(withUnknown)).KeptSuit.Plates, Does.Not.Contain(unknown), "an unknown plate should be dropped");
                Assert.That(Valid(Human().WithKeptSuit(factionStart)).KeptSuit.Plate, Is.Null, "a faction plate can't be the starting plate");

                var protean = Valid(HumanoidCharacterProfile.DefaultWithSpecies(WGProteanSystem.Species).WithKeptSuit(suit)).KeptSuit;
                Assert.That(protean.Wanted, Is.False, "a Protean asks for none");
                Assert.That(protean.Owned, "validation never takes ownership away");
            });
        });

        await db.InitPrefsAsync(user, picked);
        var prefs = await db.GetPlayerPreferencesAsync(user);
        var loaded = (HumanoidCharacterProfile) prefs!.Characters.Single().Value;
        Assert.That(loaded.KeptSuit, Is.EqualTo(picked.KeptSuit), "the suit was not saved");

        await pair.CleanReturnAsync();
    }

    private static ServerDbSqlite GetDb(RobustIntegrationTest.ServerIntegrationInstance server)
    {
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var opsLog = server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        builder.UseSqlite(conn);
        return new ServerDbSqlite(() => builder.Options, true, cfg, true, opsLog);
    }
}
