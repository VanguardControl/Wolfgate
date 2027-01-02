#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Loadouts;
using Content.Server._WG.StationRoles;
using Content.Server.CrewManifest;
using Content.Server.Station.Systems;
using Content.Server.StationRecords;
using Content.Server.StationRecords.Systems;
using Content.Shared._WG.JobCards;
using Content.Shared._WG.Roles;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Clothing;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.StationRecords;
using Robust.Client.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.JobCards;

/// <summary>A job picked as an ID card is a required first choice, and the card keeps its own title, icon and doors.</summary>
[TestFixture]
[TestOf(typeof(WGJobCardSystem))]
[TestOf(typeof(WGJobCardRules))]
public sealed class WGJobCardTest
{
    private static readonly ProtoId<WGJobCardPrototype> Handler = "WGAsfHandler";
    private static readonly ProtoId<WGJobCardPrototype> Envoy = "WGAsfEnvoy";
    private static readonly ProtoId<WGJobCardPrototype> Colonist = "WGAsfColonist";

    /// <summary>Role, then the card a character saved before the cards existed gets.</summary>
    private static readonly (string Role, string Card)[] Defaults =
    [
        ("WGAsfEnvoy", "WGAsfEnvoy"),
        ("WGAsfConcord", "WGAsfWatchOfficer"),
        ("WGAsfEnforcer", "WGAsfWarden"),
        ("WGAsfFieldResearcher", "WGAsfFieldResearcher"),
        ("WGAsfColonist", "WGAsfColonist"),
    ];

    /// <summary>The loadout group that holds a role's cards.</summary>
    private static LoadoutGroupPrototype CardGroup(WGJobCardPrototype card, IPrototypeManager proto)
    {
        var role = proto.Index<RoleLoadoutPrototype>(LoadoutSystem.GetJobPrototype(card.Role));
        return proto.Index(role.Groups[0]);
    }

    /// <summary>A character whose loadout for the card's role has that card picked.</summary>
    private static HumanoidCharacterProfile WithCard(WGJobCardPrototype card, IPrototypeManager proto)
    {
        var roleId = LoadoutSystem.GetJobPrototype(card.Role);
        var profile = HumanoidCharacterProfile.DefaultWithSpecies();
        var loadout = new RoleLoadout(roleId);
        loadout.SetDefault(profile, null, proto);
        loadout.SelectedLoadouts[CardGroup(card, proto).ID] = new List<Loadout> { new() { Prototype = card.Loadout } };
        return profile.WithLoadout(loadout);
    }

    /// <summary>Every card is offered once, by the first and required group of its own role, and prints as itself.</summary>
    [Test]
    public async Task CardsAreARequiredFirstChoice()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var cards = proto.EnumeratePrototypes<WGJobCardPrototype>().ToList();
            Assert.That(cards, Is.Not.Empty);
            Assert.That(cards.Select(c => c.Loadout.Id), Is.Unique);
            Assert.That(cards.Select(c => Loc.GetString(c.Title)), Is.Unique);

            foreach (var card in cards)
            {
                var group = CardGroup(card, proto);
                Assert.That(group.MinLimit, Is.EqualTo(1), $"{group.ID} isn't required.");
                Assert.That(group.MaxLimit, Is.EqualTo(1), $"{group.ID} allows two jobs.");
                Assert.That(group.Fallbacks, Has.Count.EqualTo(1), $"{group.ID} needs one fallback.");
                Assert.That(group.Loadouts, Does.Contain(card.Loadout), $"{card.ID} isn't offered first by its role.");
                foreach (var loadout in group.Loadouts)
                {
                    Assert.That(cards.Any(c => c.Loadout == loadout && c.Role == card.Role), Is.True,
                        $"{group.ID} offers {loadout}, which is no card of {card.Role}.");
                }

                var role = proto.Index(card.Role);
                Assert.That(proto.Index(role.StartingGear!.Value).Equipment.ContainsKey("id"), Is.False,
                    $"{role.ID} hands out an ID of its own.");
                Assert.That(server.ResolveDependency<ILocalizationManager>().HasString(card.Title), Is.True, card.ID);
                Assert.That(Loc.GetString(card.Title), Has.Length.LessThanOrEqualTo(IdCardConsoleComponent.MaxJobTitleLength), card.ID);

                var pda = entities.SpawnAttachedTo(proto.Index(card.Loadout).Equipment["id"], map.GridCoords);
                Assert.That(entities.System<SharedIdCardSystem>().TryGetIdCard(pda, out var id), Is.True, card.ID);
                Assert.That(entities.GetComponent<WGJobCardComponent>(id).Card.Id, Is.EqualTo(card.ID));
                Assert.That(id.Comp.LocalizedJobTitle, Is.EqualTo(Loc.GetString(card.Title)), "A card spawned by an admin has its own title.");
                Assert.That(id.Comp.JobIcon, Is.EqualTo(card.Icon));
                entities.DeleteEntity(pda);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Spawning writes the role over the ID; the picked card's title, icon and doors are still there after it.</summary>
    [Test]
    public async Task SpawnedCardKeepsItsOwn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var entities = server.EntMan;
        var jobCards = entities.System<WGJobCardSystem>();
        var idCards = entities.System<SharedIdCardSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            foreach (var card in proto.EnumeratePrototypes<WGJobCardPrototype>())
            {
                var role = proto.Index(card.Role);
                var mob = entities.System<StationSpawningSystem>()
                    .SpawnPlayerMob(map.GridCoords, card.Role, WithCard(card, proto), null);

                Assert.That(idCards.TryFindIdCard(mob, out var id), Is.True, $"{card.ID} spawned without an ID.");
                Assert.That(jobCards.GetCard(mob)?.Id, Is.EqualTo(card.ID));
                Assert.That(jobCards.HasCard(mob, Handler), Is.EqualTo(card.ID == Handler.Id));
                Assert.That(jobCards.HasCard(mob, Envoy), Is.EqualTo(card.ID == Envoy.Id));
                Assert.That(id.Comp.LocalizedJobTitle, Is.EqualTo(Loc.GetString(card.Title)));
                Assert.That(id.Comp.JobIcon, Is.EqualTo(card.Icon));

                var doors = new HashSet<ProtoId<AccessLevelPrototype>>(role.Access);
                doors.UnionWith(card.Access);
                foreach (var group in role.AccessGroups)
                {
                    doors.UnionWith(proto.Index(group).Tags);
                }

                Assert.That(entities.GetComponent<AccessComponent>(id).Tags, Is.EquivalentTo(doors), card.ID);
                Assert.That(entities.System<CrewManifestSystem>().GetJobFromID(id)?.Id, Is.EqualTo(card.Role.Id),
                    $"{card.ID} doesn't lead back to its role.");

                if (card.Gear is { } gear)
                {
                    var carried = new List<string?>();
                    var children = entities.AllEntityQueryEnumerator<ItemComponent, TransformComponent, MetaDataComponent>();
                    while (children.MoveNext(out var item, out _, out _, out var meta))
                    {
                        if (entities.System<SharedTransformSystem>().ContainsEntity(mob, item))
                            carried.Add(meta.EntityPrototype?.ID);
                    }

                    foreach (var tool in proto.Index(gear).Storage.Values.SelectMany(t => t))
                    {
                        Assert.That(carried, Does.Contain(tool.Id), $"{card.ID} spawned without its {tool}.");
                    }
                }

                var loose = new List<string?>();
                var dropped = entities.GetComponent<TransformComponent>(map.Grid).ChildEnumerator;
                while (dropped.MoveNext(out var child))
                {
                    if (child != mob && entities.HasComponent<ItemComponent>(child))
                        loose.Add(entities.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID);
                }

                Assert.That(loose, Is.Empty, $"{card.ID} spawned with items on the floor.");
                entities.DeleteEntity(mob);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A character saved before the cards existed keeps the job it had, and so does one with no loadout saved at all.</summary>
    [Test]
    public async Task OldCharactersKeepTheirJob()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            foreach (var (role, expected) in Defaults)
            {
                var card = proto.Index<WGJobCardPrototype>(expected);
                var blank = HumanoidCharacterProfile.DefaultWithSpecies();
                Assert.That(WGJobCardRules.Picked(blank, role, proto)?.ID, Is.EqualTo(expected), $"{role} with no loadout saved.");

                var loadout = new RoleLoadout(LoadoutSystem.GetJobPrototype(role));
                loadout.SetDefault(blank, null, proto);
                loadout.SelectedLoadouts.Remove(CardGroup(card, proto).ID);
                var old = blank.WithLoadout(loadout);

                // What the server does to a profile as it loads it.
                old.EnsureValid(null!, server.ResolveDependency<IDependencyCollection>());

                Assert.That(WGJobCardRules.Picked(old, role, proto)?.ID, Is.EqualTo(expected), $"{role} saved before the cards.");
                var mob = entities.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, role, old, null);
                Assert.That(entities.System<WGJobCardSystem>().GetCard(mob)?.Id, Is.EqualTo(expected));
                entities.DeleteEntity(mob);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The title shows up before there is a body, and the station's record names the job and not only the role.</summary>
    [Test]
    public async Task TitleReachesTheJoinMenuAndRecords()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var entities = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var card = proto.Index(Handler);
            var profile = WithCard(card, proto);
            var title = Loc.GetString(card.Title);
            Assert.That(CustomJobTitleRules.GetTitle(profile, card.Role, proto), Is.EqualTo(title));
            Assert.That(CustomJobTitleRules.JoinMenuName(proto.Index(card.Role), profile, proto), Does.Contain(title));

            // The Envoy's only card repeats the role's name, so the menu doesn't say it twice.
            var envoy = proto.Index(Envoy);
            Assert.That(CustomJobTitleRules.GetTitle(WithCard(envoy, proto), envoy.Role, proto), Is.Null);
            // A role without cards is left alone.
            Assert.That(CustomJobTitleRules.GetTitle(profile, "Contractor", proto), Is.Null);

            var station = entities.Spawn();
            var records = entities.EnsureComponent<StationRecordsComponent>(station);
            var id = entities.Spawn("WGAsfHandlerIDCard");
            var system = entities.System<StationRecordsSystem>();
            system.CreateGeneralRecord(station, id, profile.Name, profile.Age, profile.Species, profile.Gender, card.Role, null, null, profile, records);

            var key = entities.GetComponent<StationRecordKeyStorageComponent>(id).Key;
            Assert.That(key, Is.Not.Null);
            Assert.That(system.TryGetRecord<GeneralStationRecord>(key!.Value, out var record), Is.True);
            Assert.That(record!.JobTitle, Is.EqualTo(title));
            Assert.That(record.JobIcon, Is.EqualTo(card.Icon.Id));
            Assert.That(record.JobPrototype, Is.EqualTo(card.Role.Id));

            entities.DeleteEntity(id);
            entities.DeleteEntity(station);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An off-duty card draws no salary where the role's other cards do.</summary>
    [Test]
    public async Task OffDutyCardIsUnpaid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var salaries = server.System<WGStationSalarySystem>();

        await server.WaitAssertion(() =>
        {
            var station = server.EntMan.Spawn();
            foreach (var card in proto.EnumeratePrototypes<WGJobCardPrototype>())
            {
                var salary = salaries.SalaryFor(card.Role, station, WithCard(card, proto));
                Assert.That(salary?.ID, card.Paid ? Is.EqualTo(card.Role.Id) : Is.Null, card.ID);
            }

            Assert.That(proto.Index(Colonist).Paid, Is.False);
            server.EntMan.DeleteEntity(station);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The loadout window lists the cards above everything else, and won't let the pick be dropped.</summary>
    [Test]
    public async Task WindowOpensOnTheCards()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var proto = client.ProtoMan;
        var collection = client.ResolveDependency<IDependencyCollection>();
        var session = client.ResolveDependency<IPlayerManager>().LocalSession!;

        await client.WaitAssertion(() =>
        {
            foreach (var (role, _) in Defaults)
            {
                var roleProto = proto.Index<RoleLoadoutPrototype>(LoadoutSystem.GetJobPrototype(role));
                var profile = HumanoidCharacterProfile.DefaultWithSpecies();
                var loadout = new RoleLoadout(roleProto.ID);
                loadout.SetDefault(profile, session, proto);
                var catalog = new LoadoutCatalog(profile, loadout, roleProto, session, collection);
                catalog.Sync(loadout, profile.BankBalance);

                var first = catalog.Groups[0];
                Assert.That(first.Category, Is.EqualTo(LoadoutCategory.Job), role);
                Assert.That(first.Optional, Is.False, role);
                Assert.That(first.Picks, Has.Count.EqualTo(1), role);
                Assert.That(first.Entries.Select(e => e.Id.Id), Is.EquivalentTo(
                    proto.EnumeratePrototypes<WGJobCardPrototype>().Where(c => c.Role.Id == role).Select(c => c.Loadout.Id)), role);
                Assert.That(first.Entries.Select(e => e.Name), Is.Unique, role);
            }
        });

        await pair.CleanReturnAsync();
    }
}
