#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client._WG.Augments.UI;
using Content.Client._WG.Proteans;
using Content.Client._WG.Proteans.UI;
using Content.Client.Lobby;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Proteans;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Companies;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Clothing;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>
/// Buying a bonded suit: a creator save pays for the harness and its plates once and sells them back for half; only an
/// owner can pick its loadout, judges never can; spawning puts on the bought plate and saved modules, one harness out at
/// a time; a harness held safely at round end keeps its modules, one someone else wore for five minutes becomes theirs, to
/// keep but not to sell; a module taken out, or lost with the harness, isn't there next time;
/// repeated neglect and freeing end the purchase; nothing sells while the character is in the round; its wearer can change
/// plates for others their job could have brought; every card says what its plate does; and the profile keeps it through
/// the database.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBondedSuitSystem))]
public sealed class ProteanBondedShopTest
{
    private const string Harness = "WGBondedHarness";
    private const string Generic = "WGLoadoutBondedHarness";
    private const string VoltaLoadout = "WGLoadoutBondedHarnessVolta";
    private const string Flashlight = "ModsuitModuleFlashlight";
    private const string Gps = "ModsuitModuleGps";
    private static readonly ProtoId<ModPatternPrototype> Engineer = "WGPatternEngineer";
    private static readonly ProtoId<ModPatternPrototype> Volta = "WGPatternVolta";
    private static readonly ProtoId<ModPatternPrototype> Mining = "WGPatternMining";
    private static readonly ProtoId<ModPatternPrototype> Mercenary = "WGPatternMercenary";
    private static readonly ProtoId<ModPatternPrototype> Standard = "WGPatternStandard";
    private static readonly string[] JudgeRoles = { "JobSecurityGuard", "JobStationRepresentative" };

    /// <summary>A suit owned with the given plates, as the server stores it.</summary>
    private static WGBondedSuit Owned(params ProtoId<ModPatternPrototype>[] plates)
    {
        return new WGBondedSuit { Owned = true, OwnedPlates = plates.ToList() }.AsOwned();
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

    /// <summary>The proto ids of the removable modules in a bonded harness.</summary>
    private static List<string> Modules(IEntityManager entities, EntityUid harness)
    {
        return entities.System<WGProteanBondedSystem>().GetModules(harness)
            .Select(m => entities.GetComponent<MetaDataComponent>(m).EntityPrototype!.ID)
            .ToList();
    }

    private static void Fit(IEntityManager entities, EntityUid harness, string module)
    {
        var uid = entities.SpawnAttachedTo(module, entities.GetComponent<TransformComponent>(harness).Coordinates);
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
        var want = new WGBondedSuit { Wanted = true, Plates = { Engineer }, Plate = Engineer };
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithBondedSuit(want), authoritative: false));
        await server.WaitAssertion(() =>
        {
            var suit = Stored().BondedSuit;
            Assert.That(Stored().BankBalance, Is.EqualTo(1_050_000));
            Assert.That(suit.Owned, "the harness should be bought");
            Assert.That(suit.OwnedPlates, Is.EqualTo(new[] { Engineer }));
            Assert.That(suit.Plate, Is.EqualTo(Engineer));
        });

        // A copy from before the purchase, and the settled one, are not charged again.
        await Run(pair, () => prefs.SetProfile(userId, slot, start.WithBondedSuit(want), authoritative: false));
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored(), authoritative: false));
        await server.WaitAssertion(() => Assert.That(Stored().BankBalance, Is.EqualTo(1_050_000), "the suit was charged twice"));

        // A client can't grant itself a plate.
        var forged = Stored().BondedSuit.Clone();
        forged.OwnedPlates.Add(Volta);
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithBondedSuit(forged), authoritative: false));
        await server.WaitAssertion(() => Assert.That(Stored().BondedSuit.OwnedPlates, Is.EqualTo(new[] { Engineer })));

        // A plate the bank can't cover is dropped.
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithBankBalance(100_000)));
        var dear = Stored().BondedSuit.Clone();
        dear.Plates.Add(Volta);
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithBondedSuit(dear), authoritative: false));
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BankBalance, Is.EqualTo(100_000));
            Assert.That(Stored().BondedSuit.OwnedPlates, Is.EqualTo(new[] { Engineer }));
        });

        // Taking the plate off pays back half, then the harness half of its price.
        var lessPlate = Stored().BondedSuit.Clone();
        lessPlate.Plates.Clear();
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithBondedSuit(lessPlate), authoritative: false));
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BankBalance, Is.EqualTo(175_000));
            Assert.That(Stored().BondedSuit.OwnedPlates, Is.Empty);
            Assert.That(Stored().BondedSuit.Plate, Is.Null, "the starting plate went with it");
        });
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithBondedSuit(new WGBondedSuit()), authoritative: false));
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BankBalance, Is.EqualTo(575_000));
            Assert.That(Stored().BondedSuit.Owned, Is.False);
        });

        // Picking the loadout with a purchase the bank can't cover: both are dropped.
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithBankBalance(0)));
        HumanoidCharacterProfile picked = default!;
        await server.WaitPost(() =>
        {
            var session = server.ResolveDependency<IPlayerManager>().GetSessionById(userId);
            var asking = Stored().WithBondedSuit(new WGBondedSuit { Wanted = true });
            var role = new RoleLoadout("JobContractor");
            role.SetDefault(asking, session, proto, force: true);
            role.AddLoadout("MercenaryBackpack", Generic, proto);
            picked = asking.WithLoadout(role);
        });
        await Run(pair, () => prefs.SetProfile(userId, slot, picked, authoritative: false));
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BondedSuit.Owned, Is.False);
            var role = Stored().Loadouts["JobContractor"];
            Assert.That(role.SelectedLoadouts.Values.SelectMany(l => l).Any(l => l.Prototype == Generic), Is.False,
                "a loadout bringing a suit that wasn't bought should be dropped");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// While a character is in the round its suit and plates can't be sold: the save keeps the rest of the profile, pays
    /// nothing, and the player's creator is told. After the round restarts they sell.
    /// </summary>
    [Test]
    public async Task SellInRoundTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var bonded = server.EntMan.System<WGBondedSuitSystem>();
        var rounds = pair.Client.EntMan.System<WGBondedSuitInRoundSystem>();
        const int slot = 0;
        var owner = new WGBondedSuitOwner(userId, slot);

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[slot];

        await Run(pair, () => prefs.SetProfile(userId, slot, Human().WithAge(30).WithBankBalance(1_000).WithBondedSuit(Owned(Engineer))));
        await server.WaitPost(() => bonded.Track(new WGBondedSuitSystem.BondedCharacter(owner, EntityUid.Invalid, EntityUid.Invalid, "Contractor")));
        await pair.RunTicksSync(10);
        Assert.That(rounds.InRound(slot), "the player's creator should know");

        var sold = Stored().WithBondedSuit(new WGBondedSuit()).WithAge(44);
        await Run(pair, () => prefs.SetProfile(userId, slot, sold, authoritative: false));
        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(Stored().BondedSuit, Is.EqualTo(Owned(Engineer)), "a suit in the round was sold");
            Assert.That(Stored().BankBalance, Is.EqualTo(1_000));
            Assert.That(Stored().Age, Is.EqualTo(44), "the rest of the profile should save");
        }));

        var plateless = Stored().BondedSuit.Clone();
        plateless.Plates.Clear();
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithBondedSuit(plateless), authoritative: false));
        await server.WaitAssertion(() => Assert.That(Stored().BondedSuit.OwnedPlates, Is.EqualTo(new[] { Engineer }), "a plate in the round was sold"));

        await server.WaitPost(() => server.System<GameTicker>().RestartRound());
        await pair.RunTicksSync(10);
        Assert.That(rounds.InRound(slot), Is.False);
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithBondedSuit(new WGBondedSuit()), authoritative: false));
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BondedSuit.Owned, Is.False, "after the round it sells");
            Assert.That(Stored().BankBalance, Is.EqualTo(476_000));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Both paid tabs count one bill: with an augment and the suit picked, each affordable alone, both say the bank
    /// falls short, and the server drops what it can't cover. In the round the Bonded suit tab locks what is owned.
    /// </summary>
    [Test]
    public async Task CreatorBillTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var client = pair.Client;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        const int slot = 0;

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[slot];

        static IEnumerable<Control> Descendants(Control control)
        {
            return control.Children.SelectMany(child => new[] { child }.Concat(Descendants(child)));
        }

        var picked = Human().WithBankBalance(800_000)
            .WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.Eyes] = new("WGAugmentCyberEyes", null) })
            .WithBondedSuit(new WGBondedSuit { Wanted = true });

        await client.WaitAssertion(() =>
        {
            var bill = WGBondedSuitRules.CreatorBill(picked, client.ProtoMan, false);
            Assert.That(bill, Is.EqualTo(new WGCreatorBill(75_000, 0, 800_000, 0)));
            Assert.That(bill.Covered(800_000), Is.False);
            Assert.That(WGBondedSuitRules.CreatorBill(picked.WithBondedSuit(new WGBondedSuit()), client.ProtoMan, false).Covered(800_000));

            bool Says(Control editor, string key) => Descendants(editor).OfType<RichTextLabel>()
                .Any(l => l.Visible && l.GetMessage() == Loc.GetString(key));

            var augments = new WGAugmentEditor();
            augments.SetProfile(picked);
            Assert.That(Says(augments, "wg-augments-short"), Is.False, "the augment fits by itself");
            augments.SetSuitBill(bill);
            Assert.That(Says(augments, "wg-augments-short"), "the Augments tab should count the suit");

            var suits = new WGBondedSuitEditor();
            suits.SetProfile(picked, bill, false);
            Assert.That(Says(suits, "wg-augments-short"), "the Bonded suit tab should count the augment");

            // The harness and the engineer plate can't be taken off in the round; another plate can still be bought.
            var owned = Human().WithBondedSuit(Owned(Engineer));
            List<WGAugmentRowButton> Locked() => Descendants(suits).OfType<WGAugmentRowButton>().Where(c => c.Disabled).ToList();
            suits.SetProfile(owned, default, false);
            Assert.That(Locked(), Is.Empty);
            var terms = Loc.GetString("wg-bonded-suit-terms", ("minutes", 5));
            Assert.That(Descendants(suits).OfType<RichTextLabel>().Any(l => l.GetMessage() == terms), "it should say who keeps the harness");
            Assert.That(Says(suits, "wg-bonded-suit-in-round"), Is.False);
            suits.SetProfile(owned, default, true);
            Assert.That(Locked(), Has.Count.EqualTo(2));
            Assert.That(Locked().All(c => c.Pressed), "what is owned stays picked");
            Assert.That(Says(suits, "wg-bonded-suit-in-round"), "it should say why");
        });

        await Run(pair, () => prefs.SetProfile(userId, slot, Human().WithBankBalance(800_000)));
        await Run(pair, () => prefs.SetProfile(userId, slot, picked, authoritative: false));
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BankBalance, Is.EqualTo(725_000), "the augment is bought first");
            Assert.That(Stored().BondedSuit.Owned, Is.False, "and the suit no longer fits");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Only an owner may pick the bonded harness, a faction plate's only with that plate, and judges never list it.</summary>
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

            var protean = HumanoidCharacterProfile.DefaultWithSpecies(WGProteanSystem.Species).WithBondedSuit(Owned());
            Assert.Multiple(() =>
            {
                Assert.That(Valid(Human(), Generic), Is.False, "a character that owns none can't bring one");
                Assert.That(Valid(Human().WithBondedSuit(Owned()), Generic), "an owner should bring one");
                Assert.That(Valid(Human().WithBondedSuit(Owned()), VoltaLoadout), Is.False, "the Volta loadout needs the Volta plate");
                Assert.That(Valid(Human().WithBondedSuit(Owned(Volta)), VoltaLoadout), "an owner of the Volta plate should bring it");
                Assert.That(Valid(protean, Generic), Is.False, "a Protean grows its own");
            });

            HashSet<string> Listed(RoleLoadoutPrototype roleProto) => WGBondedSuitRules.Listed(roleProto, proto).Select(l => l.Id).ToHashSet();

            bool Bonded(string id) => proto.TryIndex<LoadoutPrototype>(id, out var loadout) && loadout.Effects.OfType<WGOwnsBondedSuitLoadoutEffect>().Any();

            var shop = proto.Index(WGBondedSuitRules.Shop);
            var roles = proto.EnumeratePrototypes<RoleLoadoutPrototype>().ToDictionary(r => r.ID, Listed);
            Assert.Multiple(() =>
            {
                foreach (var judge in JudgeRoles)
                {
                    Assert.That(roles.ContainsKey(judge), $"{judge} should exist");
                    Assert.That(roles.GetValueOrDefault(judge)?.Where(Bonded), Is.Empty, $"{judge} is a judge and must never list the bonded suit");
                }

                Assert.That(roles.Values.Any(r => r.Contains(Generic)), "some role should list the bonded harness");
                Assert.That(proto.Index<LoadoutGroupPrototype>("ContractorBackpack").Loadouts.Where(l => Bonded(l.Id)).Select(l => l.Id),
                    Is.EquivalentTo(new[] { Generic }), "the civilian back group lists no faction plate");

                foreach (var offer in shop.Plates.Where(o => o.Faction != null))
                {
                    var loadouts = proto.EnumeratePrototypes<LoadoutPrototype>()
                        .Where(l => l.Effects.OfType<WGOwnsBondedSuitLoadoutEffect>().Any(e => e.Plate == offer.Pattern))
                        .Select(l => l.ID)
                        .ToList();
                    Assert.That(loadouts, Is.Not.Empty, $"{offer.Pattern} is sold but no loadout brings it");
                    Assert.That(roles.Values.Any(r => loadouts.Any(r.Contains)), $"no role lists a loadout for {offer.Pattern}");
                    Assert.That(offer.Price, Is.InRange(400_000, 800_000), $"{offer.Pattern} is out of the faction plates' price band");
                }

                Assert.That(WGCompanyLoadouts.Catalogue(proto).Where(c => Bonded(c.Loadout.ID)), Is.Empty, "a company can't hand one out");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// With every plate owned, each role brings the suit only in its own faction's plates; Standard and civilian plates
    /// are for roles of no faction, and the mercenary plate for contractors and mercenaries.
    /// </summary>
    [Test]
    public async Task RolePlatesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var collection = server.ResolveDependency<IDependencyCollection>();

        await server.WaitAssertion(() =>
        {
            var shop = proto.Index(WGBondedSuitRules.Shop);
            var civilian = shop.Plates.Where(p => p.Faction == null).Select(p => p.Pattern.Id).Append(Standard.Id).ToList();
            var profile = Human().WithBondedSuit(Owned(shop.Plates.Select(p => p.Pattern).ToArray()));
            string[] Brought(string role) => WGBondedSuitRules.RolePlates(profile, role, null, shop, collection).Select(p => p.Id).ToArray();

            // By the company a job belongs to; the TSF's and PDV's civilians dress from the contractor groups, but bring
            // only their faction's plate.
            var factions = new Dictionary<string, string[]>
            {
                ["TSF"] = new[] { "WGPatternVolta" },
                ["TSFCivilian"] = new[] { "WGPatternVolta" },
                ["USSP"] = new[] { "WGPatternVaryag", "WGPatternZastavnik" },
                ["PDV"] = new[] { "WGPatternRogue" },
                ["PDVCivilian"] = new[] { "WGPatternRogue" },
                ["WGAsf"] = new[] { "WGPatternAsfField", "WGPatternAsfAegis" },
            };
            var mercenaries = new[] { "Contractor", "Mercenary" };
            var seen = new HashSet<string>();
            Assert.Multiple(() =>
            {
                foreach (var job in proto.EnumeratePrototypes<JobPrototype>())
                {
                    var role = LoadoutSystem.GetJobPrototype(job.ID);
                    if (!proto.HasIndex<RoleLoadoutPrototype>(role))
                        continue;

                    var brought = Brought(role);
                    if (factions.TryGetValue(job.AssignedCompany.Id, out var plates))
                        Assert.That(brought, Is.SubsetOf(plates), $"{job.ID} brings a plate that isn't its faction's");
                    else
                        Assert.That(brought, Is.SubsetOf(mercenaries.Contains(job.ID) ? civilian.Append(Mercenary.Id) : civilian), job.ID);
                    seen.UnionWith(brought);
                }

                Assert.That(Brought("JobContractor"), Is.EquivalentTo(civilian.Append(Mercenary.Id)));
                Assert.That(Brought("JobMercenary"), Is.EquivalentTo(civilian.Append(Mercenary.Id)));
                Assert.That(Brought("JobFugitive"), Is.EquivalentTo(civilian), "the Underground shares the mercenary back group");
                foreach (var role in new[] { "JobWGAsfEnvoy", "JobWGAsfEnforcer", "JobWGAsfFieldResearcher", "JobWGAsfColonist" })
                {
                    Assert.That(Brought(role), Is.EquivalentTo(factions["WGAsf"]), role);
                }

                Assert.That(Brought("JobTsfCivilian"), Is.EquivalentTo(factions["TSFCivilian"]));
                Assert.That(Brought("JobPdvCivilian"), Is.EquivalentTo(factions["PDVCivilian"]));

                foreach (var none in JudgeRoles)
                {
                    Assert.That(Brought(none), Is.Empty, none);
                }

                Assert.That(shop.Plates.Select(p => p.Pattern.Id), Is.SubsetOf(seen), "a plate is sold that no role can bring");

                foreach (var group in new[] { "TsfmcBackpack", "TsfmcEngiModsuit", "USSPBackpack", "PDVBackpack", "PDVInfantryBackpack", "WGAsfBackpack" })
                {
                    Assert.That(proto.Index<LoadoutGroupPrototype>(group).Loadouts.Select(l => l.Id), Does.Not.Contain(Generic), $"{group} lists the plain harness");
                }

                // Owning the suit and no faction plate, the role says what it takes.
                var bare = Human().WithBondedSuit(Owned(Engineer));
                Assert.That(new RoleLoadout("JobTsfEngineer").IsValid(bare, null, VoltaLoadout, collection, out var buy), Is.False);
                Assert.That(buy?.ToString(), Does.Contain("Volta"));
                Assert.That(new RoleLoadout("JobTsfCivilian").IsValid(bare, null, Generic, collection, out var why), Is.False);
                Assert.That(why?.ToString(), Is.EqualTo(Loc.GetString("wg-bonded-suit-loadout-contractor")));
                Assert.That(new RoleLoadout("JobFugitive").IsHidden(bare, null, "WGLoadoutBondedHarnessMercenary", collection),
                    "a role that can't bring it isn't shown it");

                // The civilians' plates sit in that shared group too, each shown only to its own faction's.
                foreach (var (civilianRole, shown, hidden) in new[]
                         {
                             ("JobTsfCivilian", "WGLoadoutBondedHarnessVoltaCivilian", "WGLoadoutBondedHarnessRogueCivilian"),
                             ("JobPdvCivilian", "WGLoadoutBondedHarnessRogueCivilian", "WGLoadoutBondedHarnessVoltaCivilian"),
                         })
                {
                    Assert.That(new RoleLoadout(civilianRole).IsHidden(bare, null, shown, collection), Is.False, civilianRole);
                    Assert.That(new RoleLoadout(civilianRole).IsHidden(bare, null, hidden, collection), civilianRole);
                    Assert.That(new RoleLoadout("JobContractor").IsHidden(profile, null, shown, collection), shown);
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Wearing it with the suit off and its plates in, the buyer changes to another plate they own that their job could
    /// have brought; not one they don't own, nor another faction's, and nobody else can.
    /// </summary>
    [Test]
    public async Task SwapTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var entities = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var bonded = entities.System<WGBondedSuitSystem>();
        var modSuit = entities.System<ModSuitSystem>();
        var inventory = entities.System<InventorySystem>();
        var verbs = entities.System<SharedVerbSystem>();
        var godmode = entities.System<SharedGodmodeSystem>();
        var map = await pair.CreateTestMap();
        var owner = new WGBondedSuitOwner(userId, 0);
        EntityUid mob = default, other = default, harness = default;
        Entity<WGBondedSuitOwnerComponent> marked = default;
        Entity<ModSuitComponent> suit = default;

        List<Verb> Swaps(EntityUid user) => verbs.GetLocalVerbs(harness, user, typeof(Verb))
            .Where(v => v.Category?.Text == Loc.GetString("wg-bonded-suit-swap-category")).ToList();

        // A fresh harness on the buyer, spawned as a job.
        void Wear(string job)
        {
            entities.DeleteEntity(harness);
            harness = entities.SpawnAttachedTo(Harness, map.GridCoords);
            Assert.That(inventory.TryEquip(mob, harness, "back", silent: true, force: true));
            bonded.OnSpawned(mob, owner, EntityUid.Invalid, (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[0], job);
            marked = (harness, entities.GetComponent<WGBondedSuitOwnerComponent>(harness));
            suit = (harness, entities.GetComponent<ModSuitComponent>(harness));
            godmode.EnableGodmode(entities.GetComponent<WGProteanHarnessComponent>(harness).Protean!.Value);
        }

        await Run(pair, () => prefs.SetProfile(userId, 0, Human().WithBondedSuit(Owned(Engineer, Volta, Mercenary))));
        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            other = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            godmode.EnableGodmode(mob);
            godmode.EnableGodmode(other);
            Wear("Contractor");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(bonded.SwapPlates(marked, mob), Is.EquivalentTo(new[] { Engineer, Mercenary }), "a contractor's other plates, not the TSF's");
            Assert.That(Swaps(mob), Has.Count.EqualTo(2));
            Assert.That(Swaps(other), Is.Empty, "only the buyer, wearing it");
            Assert.That(bonded.TrySwap(marked, mob, Mining), Is.False, "a plate not owned");
            Assert.That(bonded.TrySwap(marked, mob, Volta), Is.False, "another faction's plate");
            Assert.That(bonded.StartSwap(marked, mob, Volta), Is.False);
            modSuit.ToggleAllParts(suit, mob);
        });
        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(modSuit.GetDeployedParts(suit), Is.Not.Empty);
            Assert.That(Swaps(mob).All(v => v.Disabled), "with its plates out it can't change them");
            Assert.That(bonded.TrySwap(marked, mob, Engineer), Is.False);
            modSuit.RetractAll(suit);
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            var verb = Swaps(mob).SingleOrDefault(v => v.Text == Loc.GetString("wg-mod-pattern-engineer"));
            Assert.That(verb, Is.Not.Null);
            Assert.That(verb!.Disabled, Is.False, verb.Message);
            verb.Act!.Invoke();
            Assert.That(suit.Comp!.Pattern ?? Standard, Is.EqualTo(Standard), "it should take a moment");
        });
        await pair.RunSeconds(6f);

        await server.WaitAssertion(() =>
        {
            Assert.That(suit.Comp!.Pattern, Is.EqualTo(Engineer), "the plates should change");
            Assert.That(bonded.SwapPlates(marked, mob), Is.EquivalentTo(new[] { Standard, Mercenary }));

            // On a TSF job only the TSF's plate could have come, so the civilian ones are out of reach.
            Wear("TsfEngineer");
            Assert.That(bonded.SwapPlates(marked, mob), Is.EqualTo(new[] { Volta }));
            Assert.That(bonded.TrySwap(marked, mob, Engineer), Is.False);
            Assert.That(bonded.TrySwap(marked, mob, Volta));
            Assert.That(bonded.SwapPlates(marked, mob), Is.Empty);

            entities.DeleteEntity(mob);
            entities.DeleteEntity(other);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Spawning fits the bought plate, the role's faction plate, the saved modules, the neglect count and the same serial
    /// every time.
    /// </summary>
    [Test]
    public async Task SpawnTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var proto = server.ProtoMan;
        var map = await pair.CreateTestMap();
        var bonded = entities.System<WGBondedSuitSystem>();
        var inventory = entities.System<InventorySystem>();
        var owner = new WGBondedSuitOwner(new NetUserId(Guid.NewGuid()), 0);

        EntityUid Wear(EntityCoordinates coords)
        {
            var mob = entities.SpawnAttachedTo("MobHuman", coords);
            var harness = entities.SpawnAttachedTo(Harness, coords);
            Assert.That(inventory.TryEquip(mob, harness, "back", silent: true, force: true));
            return mob;
        }

        EntityUid Back(EntityUid mob) => inventory.TryGetSlotEntity(mob, "back", out var back) ? back.Value : EntityUid.Invalid;

        string Serial(EntityUid mob) => entities.GetComponent<MetaDataComponent>(entities.GetComponent<WGProteanHarnessComponent>(Back(mob)).Protean!.Value).EntityName;

        await server.WaitAssertion(() =>
        {
            var suit = Owned(Engineer, Volta);
            suit.Plate = Engineer;
            suit.Modules = new List<EntProtoId> { Flashlight, Gps };
            suit.Neglect = 1;
            var profile = Human().WithBondedSuit(suit);

            var mob = Wear(map.GridCoords);
            bonded.OnSpawned(mob, owner, EntityUid.Invalid, profile, "Contractor");
            var harness = Back(mob);
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<ModSuitComponent>(harness).Pattern, Is.EqualTo(Engineer), "the starting plate");
                Assert.That(Modules(entities, harness), Is.EquivalentTo(new[] { Flashlight, Gps }), "the saved modules");
                Assert.That(entities.GetComponent<WGProteanBondedHarnessComponent>(harness).NeglectCollapses, Is.EqualTo(1));
                Assert.That(entities.GetComponent<WGBondedSuitOwnerComponent>(harness).Buyer, Is.EqualTo(owner));
            });

            var serial = Serial(mob);
            Assert.That(serial, Is.EqualTo(Loc.GetString("wg-protean-bonded-serial", ("serial", owner.Serial.ToString()))));

            // A TSF engineer who picked the Volta loadout wears the Volta plate, now that last life's harness is gone.
            entities.DeleteEntity(mob);
            var role = new RoleLoadout("JobTsfEngineer");
            role.SetDefault(profile, null, proto, force: true);
            role.AddLoadout("TsfmcEngiModsuit", VoltaLoadout, proto);
            var second = Wear(map.GridCoords);
            bonded.OnSpawned(second, owner, EntityUid.Invalid, profile.WithLoadout(role), "TsfEngineer");
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<ModSuitComponent>(Back(second)).Pattern, Is.EqualTo(Volta));
                Assert.That(Serial(second), Is.EqualTo(serial), "it should be the same Protean");
            });
            entities.DeleteEntity(second);

            // A TSF civilian wears the Volta too, from the group it shares with contractors.
            var civilian = new RoleLoadout("JobTsfCivilian");
            civilian.SetDefault(profile, null, proto, force: true);
            civilian.AddLoadout("MercenaryBackpack", "WGLoadoutBondedHarnessVoltaCivilian", proto);
            var third = Wear(map.GridCoords);
            bonded.OnSpawned(third, owner, EntityUid.Invalid, profile.WithLoadout(civilian), "TsfCivilian");
            Assert.That(entities.GetComponent<ModSuitComponent>(Back(third)).Pattern, Is.EqualTo(Volta));
            entities.DeleteEntity(third);

            // Every plate sold fits the harness, and it comes out fed.
            var sold = entities.SpawnAttachedTo(Harness, map.GridCoords);
            foreach (var offer in proto.Index(WGBondedSuitRules.Shop).Plates)
            {
                Assert.That(entities.System<WGProteanBondedSystem>().TrySetPattern(sold, offer.Pattern), $"{offer.Pattern} should go on the harness");
            }

            Assert.That(entities.System<WGProteanBondedSystem>().IsFed(sold));

            // A character that owns none loses the harness.
            var thief = Wear(map.GridCoords);
            var unowned = Back(thief);
            bonded.OnSpawned(thief, owner, EntityUid.Invalid, Human(), "Contractor");
            Assert.That(entities.IsQueuedForDeletion(unowned) || entities.Deleted(unowned));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// While a harness marked as theirs is still about, a buyer who spawns gets their role's ordinary bag instead, with
    /// everything packed in the harness in it or beside them. One that is gone or going, freed or lapsed doesn't count.
    /// </summary>
    [Test]
    public async Task OneAtATimeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var proto = server.ProtoMan;
        var map = await pair.CreateTestMap();
        var bonded = entities.System<WGBondedSuitSystem>();
        var inventory = entities.System<InventorySystem>();
        var storage = entities.System<SharedStorageSystem>();
        var containers = entities.System<SharedContainerSystem>();
        var owner = new WGBondedSuitOwner(new NetUserId(Guid.NewGuid()), 0);
        var profile = Human().WithBondedSuit(Owned(Engineer, Volta));
        var packed = new List<EntityUid>();

        EntityUid Spawn(HumanoidCharacterProfile who, string job, int items = 0)
        {
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var harness = entities.SpawnAttachedTo(Harness, map.GridCoords);
            Assert.That(inventory.TryEquip(mob, harness, "back", silent: true, force: true));
            packed.Clear();
            for (var i = 0; i < items; i++)
            {
                var item = entities.SpawnAttachedTo("SheetSteel", map.GridCoords);
                Assert.That(storage.Insert(harness, item, out _, playSound: false, stackAutomatically: false), $"{i} sheets should fit the harness");
                packed.Add(item);
            }

            bonded.OnSpawned(mob, owner, EntityUid.Invalid, who, job);
            return mob;
        }

        string Bag(EntityUid mob) => inventory.TryGetSlotEntity(mob, "back", out var back)
            ? entities.GetComponent<MetaDataComponent>(back.Value).EntityPrototype!.ID
            : "nothing";

        // An engineer's group falls back to the plating, which is no bag, so the first bag it lists stands in.
        var role = new RoleLoadout("JobTsfEngineer");
        EntityUid first = default, second = default;
        await server.WaitAssertion(() =>
        {
            first = Spawn(profile, "Contractor");
            Assert.That(Bag(first), Is.EqualTo(Harness));
            Assert.That(inventory.TryGetSlotEntity(first, "back", out var harness));
            Assert.That(bonded.Outstanding(owner), Is.EqualTo(harness));

            second = Spawn(profile, "Contractor", items: 5);
            Assert.That(Bag(second), Is.EqualTo("ClothingBackpack"), "the last one is still about");
            Assert.That(bonded.Outstanding(owner), Is.EqualTo(harness), "and still theirs");

            role.SetDefault(profile, null, proto, force: true);
            role.AddLoadout("TsfmcEngiModsuit", VoltaLoadout, proto);
            Assert.That(Bag(Spawn(profile.WithLoadout(role), "TsfEngineer")), Is.EqualTo("ClothingBackpackTsfmc"));
            Spawn(profile, "Contractor", items: 5);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(packed, Has.Count.EqualTo(5));
            Assert.That(packed.All(i => !entities.Deleted(i)), "nothing packed should go with the harness");
            Assert.That(packed.Any(i => containers.IsEntityInContainer(i)), "what fits should be in the bag");

            // Its wearer's old body is going, as a cryo body does when they respawn.
            entities.QueueDeleteEntity(first);
            Assert.That(bonded.Outstanding(owner), Is.Null);
            var third = Spawn(profile, "Contractor");
            Assert.That(Bag(third), Is.EqualTo(Harness), "with the last one gone they get another");

            // Freed or lapsed, it is no longer theirs.
            Assert.That(inventory.TryGetSlotEntity(third, "back", out var lapsed));
            entities.GetComponent<WGBondedSuitOwnerComponent>(lapsed!.Value).Buyer = null;
            Assert.That(Bag(Spawn(profile, "Contractor")), Is.EqualTo(Harness));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A bonded harness aboard a ship that is sold goes with it, leaving what was packed in it.</summary>
    [Test]
    public async Task SoldShipTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var bonded = entities.System<WGBondedSuitSystem>();
        var owner = new WGBondedSuitOwner(new NetUserId(Guid.NewGuid()), 0);

        await server.WaitAssertion(() =>
        {
            var harness = entities.SpawnAttachedTo(Harness, map.GridCoords);
            bonded.Outfit(harness, owner, Human().WithBondedSuit(Owned()), null);
            var item = entities.SpawnAttachedTo("SheetSteel", map.GridCoords);
            Assert.That(entities.System<SharedStorageSystem>().Insert(harness, item, out _, playSound: false));

            bonded.ClearFromSale(map.Grid.Owner);
            Assert.That(entities.Deleted(harness));
            Assert.That(bonded.Outstanding(owner), Is.Null, "its buyer should get another");
            Assert.That(entities.Deleted(item), Is.False, "the rest is the ship's buyer's");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Every faction plate brings something of its own, and each card says what its plate does in one line; only the
    /// Loader leaks, as its parts do.
    /// </summary>
    [Test]
    public async Task PlateTextTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var client = pair.Client;
        var shop = server.ProtoMan.Index(WGBondedSuitRules.Shop);

        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var pattern in server.ProtoMan.EnumeratePrototypes<ModPatternPrototype>())
            {
                var holds = new[] { "head", "outerClothing" }.All(slot =>
                    server.ProtoMan.Index(pattern.Parts[slot]).TryComp<ModSealedComponentsComponent>(out var sealedComps, server.EntMan.ComponentFactory)
                    && sealedComps.Components.ContainsKey("PressureProtection"));
                Assert.That(pattern.Airtight, Is.EqualTo(holds), $"{pattern.ID}: run Tools/_WG/Modsuits/patterns.py");
            }
        }));

        await client.WaitAssertion(() =>
        {
            string Text(ProtoId<ModPatternPrototype> plate) => WGBondedPlateText.Describe(client.ProtoMan.Index(plate), client.ProtoMan, client.EntMan.ComponentFactory);

            // "Built in", by the plate, or room for more modules than Standard.
            var extras = new Dictionary<string, string>
            {
                ["WGPatternVolta"] = "insulated gauntlets",
                ["WGPatternVaryag"] = "integrated flash protection",
                ["WGPatternMercenary"] = "ionic jump jet",
                ["WGPatternAsfField"] = "voidboots",
                ["WGPatternAsfAegis"] = "integrated hardlight shield",
                ["WGPatternRogue"] = Loc.GetString("wg-bonded-suit-plate-room", ("room", 20)),
                ["WGPatternZastavnik"] = Loc.GetString("wg-bonded-suit-plate-room", ("room", 20)),
            };

            Assert.Multiple(() =>
            {
                foreach (var plate in shop.Plates.Select(p => p.Pattern).Append(Standard))
                {
                    var text = Text(plate);
                    TestContext.Out.WriteLine($"{plate.Id}: {text}");
                    Assert.That(text, Does.StartWith("Stops ").Or.StartWith(Loc.GetString("wg-bonded-suit-plate-leaks")), plate.Id);
                    Assert.That(text, Does.Not.Contain("{").And.Not.Contain("wg-").And.Not.Contain("[").And.Not.Contain("\n"), plate.Id);
                    Assert.That(text, Does.Contain("Module room: "), plate.Id);
                    Assert.That(text.Contains(Loc.GetString("wg-bonded-suit-plate-leaks")), Is.EqualTo(plate.Id == "WGPatternLoader"), plate.Id);
                }

                foreach (var offer in shop.Plates.Where(p => p.Faction != null))
                {
                    Assert.That(extras.ContainsKey(offer.Pattern.Id), $"{offer.Pattern} has nothing of its own");
                    Assert.That(Text(offer.Pattern), Does.Contain(extras.GetValueOrDefault(offer.Pattern.Id, "?")));
                }

                Assert.That(Text("WGPatternMercenary"), Does.Contain("Spall Liner, Blast Liner"));
            });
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
        var bonded = entities.System<WGBondedSuitSystem>();
        var minds = entities.System<SharedMindSystem>();
        var inventory = entities.System<InventorySystem>();
        var mobState = entities.System<MobStateSystem>();
        var map = await pair.CreateTestMap();
        const int slot = 0;
        var owner = new WGBondedSuitOwner(userId, slot);

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[slot];

        await Run(pair, () => prefs.SetProfile(userId, slot, Human().WithBondedSuit(Owned())));
        EntityUid mob = default, mind = default, harness = default;
        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            mind = minds.CreateMind(userId).Owner;
            minds.TransferTo(mind, mob);
            harness = entities.SpawnAttachedTo(Harness, map.GridCoords);
            Assert.That(inventory.TryEquip(mob, harness, "back", silent: true, force: true));
            bonded.OnSpawned(mob, owner, mind, Stored(), null);
            Fit(entities, harness, Flashlight);
        });

        // Alive in its own body, on a paused map as someone asleep in cryo is: the module is saved.
        var maps = entities.System<SharedMapSystem>();
        await server.WaitPost(() => maps.SetPaused(map.MapId, true));
        await Run(pair, () => bonded.SaveAllAtRoundEnd());
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BondedSuit.Modules.Select(m => m.Id), Is.EqualTo(new[] { Flashlight }));
            maps.SetPaused(map.MapId, false);
        });

        // Dead at the end: nothing changes.
        await server.WaitPost(() =>
        {
            Fit(entities, harness, Gps);
            mobState.ChangeMobState(mob, MobState.Dead);
        });
        await Run(pair, () => bonded.SaveAllAtRoundEnd());
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BondedSuit.Modules.Select(m => m.Id), Is.EqualTo(new[] { Flashlight }), "a dead buyer's modules were saved");
            Assert.That(Stored().BondedSuit.Owned, "dying doesn't lose the purchase");
        });

        // Alive again but the harness left on the floor: nothing changes.
        await server.WaitPost(() =>
        {
            mobState.ChangeMobState(mob, MobState.Alive);
            Assert.That(inventory.TryUnequip(mob, "back", silent: true, force: true));
        });
        await Run(pair, () => bonded.SaveAllAtRoundEnd());
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BondedSuit.Modules.Select(m => m.Id), Is.EqualTo(new[] { Flashlight }), "a harness left behind was saved");
            Assert.That(Stored().BondedSuit.Owned);
        });

        await server.WaitPost(() =>
        {
            minds.WipeMind(mind);
            entities.DeleteEntity(mob);
            entities.DeleteEntity(harness);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Whoever holds it safely at round end and has worn it five minutes owns it, with its plate and modules, and the buyer
    /// loses it. Before that, and if the taker would gain nothing, nobody's purchase changes.
    /// </summary>
    [Test]
    public async Task TheftTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var entities = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var bonded = entities.System<WGBondedSuitSystem>();
        var minds = entities.System<SharedMindSystem>();
        var inventory = entities.System<InventorySystem>();
        var map = await pair.CreateTestMap();
        const int slot = 0;
        var thiefOwner = new WGBondedSuitOwner(userId, slot);
        // The buyer has left: their profile is only in the database.
        var buyerUser = new NetUserId(Guid.NewGuid());
        var buyer = new WGBondedSuitOwner(buyerUser, 0);

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[slot];

        var bought = Owned(Engineer);
        bought.Plate = Engineer;
        var buyerProfile = Human().WithBondedSuit(bought);
        await db.InitPrefsAsync(buyerUser, buyerProfile, default);
        await Run(pair, () => prefs.SetProfile(userId, slot, Human()));

        EntityUid thief = default, thiefMind = default, harness = default;
        await server.WaitPost(() =>
        {
            harness = entities.SpawnAttachedTo(Harness, map.GridCoords);
            bonded.Outfit(harness, buyer, buyerProfile, null);

            thief = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            thiefMind = minds.CreateMind(userId).Owner;
            minds.TransferTo(thiefMind, thief);
            bonded.OnSpawned(thief, thiefOwner, thiefMind, Stored(), null);
            Assert.That(inventory.TryEquip(thief, harness, "back", silent: true, force: true));
            Fit(entities, harness, Gps);
        });

        async Task<WGBondedSuit> BuyerSuit()
        {
            var buyerPrefs = await db.GetPlayerPreferencesAsync(buyerUser, default);
            return ((HumanoidCharacterProfile) buyerPrefs!.Characters[0]).BondedSuit;
        }

        WGBondedSuitOwnerComponent Mark() => entities.GetComponent<WGBondedSuitOwnerComponent>(harness);

        // Worn for a moment, then carried: it is still the buyer's.
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(bonded.WornFor((harness, Mark()), thief), Is.InRange(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30)));
            Assert.That(bonded.SaveAtRoundEnd((harness, Mark())), Is.Null, "a moment on their back isn't enough");
            Assert.That(Mark().Buyer, Is.EqualTo(buyer));

            // A judge can't keep what they confiscate, however long they wore it.
            Mark().WornSince -= TimeSpan.FromMinutes(6);
            bonded.Track(new WGBondedSuitSystem.BondedCharacter(thiefOwner, thiefMind, thief, "SecurityGuard"));
            Assert.That(bonded.SaveAtRoundEnd((harness, Mark())), Is.Null, "a judge kept it");
            bonded.Track(new WGBondedSuitSystem.BondedCharacter(thiefOwner, thiefMind, thief, null));
            Mark().WornSince += TimeSpan.FromMinutes(6);

            // On and off again, it adds up.
            Mark().WornSince -= TimeSpan.FromMinutes(3);
            Assert.That(inventory.TryUnequip(thief, "back", silent: true, force: true));
            Assert.That(inventory.TryEquip(thief, harness, "back", silent: true, force: true));
            Assert.That(bonded.SaveAtRoundEnd((harness, Mark())), Is.Null);
            Mark().WornSince -= TimeSpan.FromMinutes(3);
        });

        // Someone with a suit and that plate already would gain nothing, so nobody loses anything.
        await Run(pair, () => prefs.SetProfile(userId, slot, Human().WithBondedSuit(Owned(Engineer))));
        await Run(pair, () => bonded.SaveAllAtRoundEnd());
        Assert.That(await BuyerSuit(), Is.EqualTo(bought), "the buyer should keep what the taker has no use for");
        Assert.That(Stored().BondedSuit, Is.EqualTo(Owned(Engineer)));
        await server.WaitAssertion(() => Assert.That(Mark().Buyer, Is.EqualTo(buyer)));
        await Run(pair, () => prefs.SetProfile(userId, slot, Human()));

        await Run(pair, () => bonded.SaveAllAtRoundEnd());
        var lost = await BuyerSuit();
        await server.WaitAssertion(() =>
        {
            var taken = Stored().BondedSuit;
            Assert.Multiple(() =>
            {
                Assert.That(lost.Owned, Is.False, "the buyer should lose a suit someone else ended the round with");
                Assert.That(taken.Owned, "the thief should own it");
                Assert.That(taken.OwnedPlates, Is.EqualTo(new[] { Engineer }), "with the plate it wore");
                Assert.That(taken.Found, "it wasn't paid for");
                Assert.That(taken.FoundPlates, Is.EqualTo(new[] { Engineer }));
                Assert.That(WGBondedSuitRules.Restored(lost)?.OwnedPlates, Is.EqualTo(new[] { Engineer }), "staff should be able to give the buyer theirs back");
                Assert.That(taken.Plate, Is.EqualTo(Engineer));
                Assert.That(taken.Modules.Select(m => m.Id), Is.EqualTo(new[] { Gps }), "and the modules in it");
                Assert.That(entities.GetComponent<WGBondedSuitOwnerComponent>(harness).Buyer, Is.EqualTo(thiefOwner));
            });

            minds.WipeMind(thiefMind);
        });

        // Next lobby, taking it off in the creator pays the thief nothing.
        var balance = Stored().BankBalance;
        await server.WaitPost(() => server.System<GameTicker>().RestartRound());
        await pair.RunTicksSync(10);
        Assert.That(Stored().BondedSuit.Modules, Has.Count.EqualTo(1), "clearing the round destroys nothing");
        await Run(pair, () => prefs.SetProfile(userId, slot, Stored().WithBondedSuit(new WGBondedSuit()), authoritative: false));
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BondedSuit.Owned, Is.False);
            Assert.That(Stored().BankBalance, Is.EqualTo(balance), "a stolen suit was sold for money");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The saved modules follow the harness: one taken out leaves the list at once, one put in joins it only if the harness is
    /// held safely at round end, and a harness that is destroyed takes them all, so none is both kept and brought back.
    /// </summary>
    [Test]
    public async Task ModulesFollowTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var entities = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var bonded = entities.System<WGBondedSuitSystem>();
        var containers = entities.System<SharedContainerSystem>();
        var map = await pair.CreateTestMap();
        const int slot = 0;
        var owner = new WGBondedSuitOwner(userId, slot);

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[slot];
        List<string> Saved() => Stored().BondedSuit.Modules.Select(m => m.Id).ToList();

        var suit = Owned();
        suit.Modules = new List<EntProtoId> { Flashlight, Gps };
        await Run(pair, () => prefs.SetProfile(userId, slot, Human().WithBondedSuit(suit)));

        EntityUid harness = default;
        await server.WaitAssertion(() =>
        {
            harness = entities.SpawnAttachedTo(Harness, map.GridCoords);
            bonded.Outfit(harness, owner, Stored(), null);
            var inside = entities.GetComponent<ModSuitComponent>(harness).ModulesContainer;
            var light = inside.ContainedEntities.First(m => entities.GetComponent<MetaDataComponent>(m).EntityPrototype!.ID == Flashlight);
            Assert.That(containers.Remove(light, inside, force: true));
        });
        await PoolManager.WaitUntil(server, () => Saved().Count == 1, maxTicks: 600);
        Assert.That(Saved(), Is.EqualTo(new[] { Gps }), "a module taken out stayed on the list");

        // Put another in and left it on the floor: only what was saved and is still in it.
        await server.WaitPost(() => Fit(entities, harness, Flashlight));
        await Run(pair, () => bonded.SaveAllAtRoundEnd());
        Assert.That(Saved(), Is.EqualTo(new[] { Gps }));

        await server.WaitPost(() => entities.DeleteEntity(harness));
        await PoolManager.WaitUntil(server, () => Saved().Count == 0, maxTicks: 600);
        await server.WaitAssertion(() =>
        {
            Assert.That(Saved(), Is.Empty, "a destroyed harness brought its modules back");
            Assert.That(Stored().BondedSuit.Owned, "but the suit is still theirs");
            var next = entities.SpawnAttachedTo(Harness, map.GridCoords);
            bonded.Outfit(next, owner, Stored(), null);
            Assert.That(Modules(entities, next), Is.Empty);
            entities.DeleteEntity(next);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A Protean can't own one, so one it holds at round end changes nothing for the buyer.</summary>
    [Test]
    public async Task ProteanHolderTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var entities = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var bonded = entities.System<WGBondedSuitSystem>();
        var minds = entities.System<SharedMindSystem>();
        var map = await pair.CreateTestMap();
        const int slot = 0;
        var buyerUser = new NetUserId(Guid.NewGuid());
        var buyer = new WGBondedSuitOwner(buyerUser, 0);
        var buyerProfile = Human().WithBondedSuit(Owned(Engineer));
        await db.InitPrefsAsync(buyerUser, buyerProfile, default);
        await Run(pair, () => prefs.SetProfile(userId, slot, HumanoidCharacterProfile.DefaultWithSpecies(WGProteanSystem.Species)));

        EntityUid protean = default, mind = default, harness = default;
        WGBondedSuitSystem.BondedCharacter holder = default!;
        await server.WaitPost(() =>
        {
            protean = entities.SpawnAttachedTo("MobWGProtean", map.GridCoords);
            mind = minds.CreateMind(userId).Owner;
            minds.TransferTo(mind, protean);
            holder = new WGBondedSuitSystem.BondedCharacter(new WGBondedSuitOwner(userId, slot), mind, protean, null);
            bonded.Track(holder);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            harness = entities.SpawnAttachedTo(Harness, map.GridCoords);
            bonded.Outfit(harness, buyer, buyerProfile, null);
            Assert.That(entities.System<SharedHandsSystem>().TryPickupAnyHand(protean, harness, checkActionBlocker: false), "the Protean should hold it");
            Assert.That(bonded.IsSafe(holder), "the Protean holds it safely");
            entities.GetComponent<WGBondedSuitOwnerComponent>(harness).Worn[protean] = TimeSpan.FromMinutes(10);
            Assert.That(bonded.SaveAtRoundEnd((harness, entities.GetComponent<WGBondedSuitOwnerComponent>(harness))), Is.Null, "nothing should be written");
            Assert.That(entities.GetComponent<WGBondedSuitOwnerComponent>(harness).Buyer, Is.EqualTo(buyer), "it is still the buyer's");
        });

        await Run(pair, () => bonded.SaveAllAtRoundEnd());
        var stored = await db.GetPlayerPreferencesAsync(buyerUser, default);
        Assert.That(((HumanoidCharacterProfile) stored!.Characters[0]).BondedSuit, Is.EqualTo(buyerProfile.BondedSuit), "the buyer should keep it");
        await server.WaitPost(() =>
        {
            minds.WipeMind(mind);
            entities.DeleteEntity(protean);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A round the buyer ends holding it fed takes one starvation off, once, and never below none; not if it ended thin
    /// or starved in the round, even if it was fed back up.
    /// </summary>
    [Test]
    public async Task NeglectEasesTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var entities = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var bonded = entities.System<WGBondedSuitSystem>();
        var minds = entities.System<SharedMindSystem>();
        var nanomass = entities.System<WGNanomassSystem>();
        var inventory = entities.System<InventorySystem>();
        var godmode = entities.System<SharedGodmodeSystem>();
        var map = await pair.CreateTestMap();

        // One character a slot, as the round counts each once.
        HumanoidCharacterProfile Stored(int slot) => (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[slot];

        async Task<int> EndRound(int slot, int neglect, Func<EntityUid, Task>? during = null)
        {
            var suit = Owned();
            suit.Neglect = neglect;
            await Run(pair, () => prefs.SetProfile(userId, slot, Human().WithBondedSuit(suit)));
            EntityUid mob = default, mind = default, protean = default;
            await server.WaitPost(() =>
            {
                mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
                mind = minds.CreateMind(userId).Owner;
                minds.TransferTo(mind, mob);
                var harness = entities.SpawnAttachedTo(Harness, map.GridCoords);
                Assert.That(inventory.TryEquip(mob, harness, "back", silent: true, force: true));
                bonded.OnSpawned(mob, new WGBondedSuitOwner(userId, slot), mind, Stored(slot), null);
                protean = entities.GetComponent<WGProteanHarnessComponent>(harness).Protean!.Value;
                godmode.EnableGodmode(mob);
                godmode.EnableGodmode(protean);
            });
            await pair.RunTicksSync(5);
            if (during != null)
                await during(protean);

            await Run(pair, () => bonded.SaveAllAtRoundEnd());
            var ended = Stored(slot).BondedSuit.Neglect;
            await Run(pair, () => bonded.SaveAllAtRoundEnd());
            Assert.That(Stored(slot).BondedSuit.Neglect, Is.EqualTo(ended), "a round counts once");
            await server.WaitPost(() =>
            {
                minds.WipeMind(mind);
                entities.DeleteEntity(mob);
            });
            return ended;
        }

        Assert.That(await EndRound(0, 2), Is.EqualTo(1), "ending fed takes one off");
        Assert.That(await EndRound(1, 0), Is.Zero, "never below none");
        Assert.That(await EndRound(2, 2, async protean =>
        {
            await server.WaitPost(() => nanomass.SetMass(protean, 2f));
            await pair.RunTicksSync(5);
        }), Is.EqualTo(2), "ending thin takes nothing off");
        Assert.That(await EndRound(3, 1, async protean =>
        {
            await ProteanBondedTest.Starve(pair, protean, 61);
            await PoolManager.WaitUntil(server, () => Stored(3).BondedSuit.Neglect == 2, maxTicks: 600);
            await server.WaitPost(() =>
            {
                var seed = nanomass.GetSeed(protean)!.Value.Owner;
                entities.GetComponent<WGProteanSeedComponent>(seed).ReformTime = TimeSpan.FromSeconds(1);
                nanomass.SetMass(protean, 100f);
            });
            await PoolManager.WaitUntil(server, () => !entities.HasComponent<WGProteanDormantComponent>(protean), maxTicks: 600);
        }), Is.EqualTo(2), "a round it starved in takes nothing off, though it was fed back up");

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Each starvation while its buyer or nobody wears it counts on the buyer's profile, and the count reaching the limit
    /// lapses the purchase. One on someone else's back counts for nothing.
    /// </summary>
    [Test]
    public async Task NeglectTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var entities = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var bonded = entities.System<WGBondedSuitSystem>();
        var map = await pair.CreateTestMap();
        const int slot = 0;
        var owner = new WGBondedSuitOwner(userId, slot);
        var limit = server.ProtoMan.Index(WGBondedSuitRules.Shop).NeglectLapse;

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[slot];

        // Spawns a harness for the stored profile, on someone's back if given, and starves its Protean.
        async Task<EntityUid> Starve(EntityUid? wearer = null)
        {
            EntityUid harness = default, protean = default;
            await server.WaitPost(() =>
            {
                harness = entities.SpawnAttachedTo(Harness, map.GridCoords);
                bonded.Outfit(harness, owner, Stored(), null);
                protean = entities.GetComponent<WGProteanHarnessComponent>(harness).Protean!.Value;
                if (wearer is { } who)
                {
                    entities.System<InventorySystem>().TryUnequip(who, "back", silent: true, force: true);
                    Assert.That(entities.System<InventorySystem>().TryEquip(who, harness, "back", silent: true, force: true));
                }
            });
            await ProteanBondedTest.Starve(pair, protean, 61);
            return harness;
        }

        await Run(pair, () => prefs.SetProfile(userId, slot, Human().WithBondedSuit(Owned())));
        EntityUid buyer = default, thief = default;
        await server.WaitPost(() =>
        {
            buyer = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            thief = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            entities.System<SharedGodmodeSystem>().EnableGodmode(buyer);
            entities.System<SharedGodmodeSystem>().EnableGodmode(thief);
            bonded.Track(new WGBondedSuitSystem.BondedCharacter(owner, EntityUid.Invalid, buyer, null));
        });

        var stolen = await Starve(thief);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGProteanDormantComponent>(entities.GetComponent<WGProteanHarnessComponent>(stolen).Protean));
            Assert.That(entities.GetComponent<WGProteanBondedHarnessComponent>(stolen).NeglectCollapses, Is.Zero, "a thief's neglect isn't the buyer's");
            Assert.That(Stored().BondedSuit.Neglect, Is.Zero);
        });

        var first = await Starve(buyer);
        await PoolManager.WaitUntil(server, () => Stored().BondedSuit.Neglect == 1, maxTicks: 600);
        await server.WaitAssertion(() => Assert.That(Stored().BondedSuit.Owned, "one starvation is not enough to lapse"));

        var near = Owned();
        near.Neglect = limit - 1;
        await Run(pair, () => prefs.SetProfile(userId, slot, Human().WithBondedSuit(near)));
        var second = await Starve();
        await PoolManager.WaitUntil(server, () => !Stored().BondedSuit.Owned, maxTicks: 600);
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BondedSuit.Owned, Is.False, $"starving {limit} times should lapse the purchase");
            Assert.That(entities.GetComponent<WGProteanBondedHarnessComponent>(second).NeglectCollapses, Is.EqualTo(limit));
            Assert.That(entities.GetComponent<WGBondedSuitOwnerComponent>(second).Buyer, Is.Null);
            entities.DeleteEntity(second);
            entities.DeleteEntity(buyer);
            entities.DeleteEntity(thief);
            Assert.That(entities.Deleted(first) && entities.Deleted(stolen));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// One a thief wore last starves at nobody's cost, on the ground or just after its buyer puts it back on; once its
    /// buyer has had it back a minute, it is theirs to neglect again, worn or not.
    /// </summary>
    [Test]
    public async Task ThiefDropsItTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var entities = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var bonded = entities.System<WGBondedSuitSystem>();
        var inventory = entities.System<InventorySystem>();
        var godmode = entities.System<SharedGodmodeSystem>();
        var map = await pair.CreateTestMap();
        const int slot = 0;
        var owner = new WGBondedSuitOwner(userId, slot);

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[slot];

        await Run(pair, () => prefs.SetProfile(userId, slot, Human().WithBondedSuit(Owned())));
        EntityUid buyer = default, thief = default;
        await server.WaitPost(() =>
        {
            buyer = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            thief = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            godmode.EnableGodmode(buyer);
            godmode.EnableGodmode(thief);
            bonded.Track(new WGBondedSuitSystem.BondedCharacter(owner, EntityUid.Invalid, buyer, null));
        });

        // Puts a harness on each of them in turn, taking it off the last, then starves its Protean. Gives what it counted.
        async Task<int> Starve(bool dropped, bool longBack, params EntityUid[] wearers)
        {
            EntityUid harness = default, protean = default;
            await server.WaitPost(() =>
            {
                harness = entities.SpawnAttachedTo(Harness, map.GridCoords);
                bonded.Outfit(harness, owner, Stored(), null);
                protean = entities.GetComponent<WGProteanHarnessComponent>(harness).Protean!.Value;
                for (var i = 0; i < wearers.Length; i++)
                {
                    Assert.That(inventory.TryEquip(wearers[i], harness, "back", silent: true, force: true));
                    if (dropped || i < wearers.Length - 1)
                        Assert.That(inventory.TryUnequip(wearers[i], "back", silent: true, force: true));
                }

                var mark = entities.GetComponent<WGBondedSuitOwnerComponent>(harness);
                if (longBack)
                {
                    Assert.That(mark.TakenBack, Is.Not.Null, "it should know its buyer took it back");
                    mark.TakenBack -= TimeSpan.FromSeconds(61);
                }
            });
            await ProteanBondedTest.Starve(pair, protean, 61);

            var count = 0;
            await server.WaitAssertion(() =>
            {
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(protean), "it should collapse either way");
                count = entities.GetComponent<WGProteanBondedHarnessComponent>(harness).NeglectCollapses;
                entities.DeleteEntity(harness);
            });
            return count;
        }

        Assert.That(await Starve(true, false, thief), Is.Zero, "dropped by a thief");
        Assert.That(await Starve(true, false, buyer, thief), Is.Zero, "dropped by a thief who took it off its buyer");
        Assert.That(await Starve(false, false, thief, buyer), Is.Zero, "only just taken back");
        Assert.That(Stored().BondedSuit.Neglect, Is.Zero);

        Assert.That(await Starve(false, true, thief, buyer), Is.EqualTo(1), "its buyer has had it back a while");
        await PoolManager.WaitUntil(server, () => Stored().BondedSuit.Neglect == 1, maxTicks: 600);
        Assert.That(await Starve(true, false, buyer), Is.EqualTo(2), "dropped by its buyer");
        await PoolManager.WaitUntil(server, () => Stored().BondedSuit.Neglect == 2, maxTicks: 600);

        await server.WaitPost(() =>
        {
            entities.DeleteEntity(buyer);
            entities.DeleteEntity(thief);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A freed bonded Protean takes the purchase with it.</summary>
    [Test]
    public async Task FreedTest()
    {
        var (pair, userId) = await Lobby();
        await using var _ = pair;
        var server = pair.Server;
        var entities = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var bonded = entities.System<WGBondedSuitSystem>();
        var bondedProteans = entities.System<WGProteanBondedSystem>();
        var nanomass = entities.System<WGNanomassSystem>();
        var map = await pair.CreateTestMap();
        const int slot = 0;

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(userId).Characters[slot];

        await Run(pair, () => prefs.SetProfile(userId, slot, Human().WithBondedSuit(Owned())));
        EntityUid harness = default, protean = default;
        await server.WaitPost(() =>
        {
            harness = entities.SpawnAttachedTo(Harness, map.GridCoords);
            protean = entities.SpawnAttachedTo("MobWGProtean", map.GridCoords);
            bonded.Outfit(harness, new WGBondedSuitOwner(userId, slot), Stored(), null);
            nanomass.SetMass(entities.GetComponent<WGProteanHarnessComponent>(harness).Protean!.Value, 0f);
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
            Assert.That(bondedProteans.TryFree((harness, entities.GetComponent<WGProteanBondedHarnessComponent>(harness)), protean),
                "a collapsed bonded Protean nobody wears should come free"));
        await PoolManager.WaitUntil(server, () => !Stored().BondedSuit.Owned, maxTicks: 600);
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BondedSuit.Owned, Is.False, "freeing it should end the purchase");
            Assert.That(Stored().BondedSuit.OwnedPlates, Is.Empty);
            entities.DeleteEntity(harness);
            entities.DeleteEntity(protean);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The profile keeps, copies, validates and saves the bonded suit.</summary>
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
            suit.Found = true;
            suit.FoundPlates = new List<ProtoId<ModPatternPrototype>> { Volta };
            suit.Lost = WGBondedSuitRules.Lost(Owned(Mining)).Lost;
            picked = Valid(Human().WithBondedSuit(suit));

            // Not a static field: the YAML linter checks static prototype ids.
            var unknown = new ProtoId<ModPatternPrototype>("WGPatternDoesNotExist");
            var withUnknown = suit.Clone();
            withUnknown.Plates.Add(unknown);
            var factionStart = suit.Clone();
            factionStart.Plate = Volta;

            Assert.Multiple(() =>
            {
                Assert.That(Human().BondedSuit, Is.EqualTo(new WGBondedSuit()), "a new character owns none");
                Assert.That(picked.BondedSuit, Is.EqualTo(suit), "validation changed a valid suit");
                Assert.That(picked.Clone().BondedSuit, Is.EqualTo(suit), "copies drop the suit");
                Assert.That(picked.Clone().BondedSuit, Is.Not.SameAs(picked.BondedSuit), "copies share the suit");
                Assert.That(picked.MemberwiseEquals(picked.Clone()), Is.True);
                Assert.That(picked.Clone().GetHashCode(), Is.EqualTo(picked.GetHashCode()));
                Assert.That(picked.MemberwiseEquals(picked.WithBondedSuit(new WGBondedSuit())), Is.False);
                Assert.That(Valid(Human().WithBondedSuit(withUnknown)).BondedSuit.Plates, Does.Not.Contain(unknown), "an unknown plate should be dropped");
                Assert.That(Valid(Human().WithBondedSuit(factionStart)).BondedSuit.Plate, Is.Null, "a faction plate can't be the starting plate");

                var protean = Valid(HumanoidCharacterProfile.DefaultWithSpecies(WGProteanSystem.Species).WithBondedSuit(suit)).BondedSuit;
                Assert.That(protean.Wanted, Is.False, "a Protean asks for none");
                Assert.That(protean.Owned, "validation never takes ownership away");
            });
        });

        await db.InitPrefsAsync(user, picked);
        var prefs = await db.GetPlayerPreferencesAsync(user);
        var loaded = (HumanoidCharacterProfile) prefs!.Characters.Single().Value;
        Assert.That(loaded.BondedSuit, Is.EqualTo(picked.BondedSuit), "the suit was not saved");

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
