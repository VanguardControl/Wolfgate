using System.Collections.Generic;
using System.Linq;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>Modsuits come only from Proteans: no control unit can be spawned, handed out or loaded from a map.</summary>
[TestFixture]
public sealed class ProteanLockTest
{
    private const string Harness = "WGProteanHarness";

    /// <summary>The bonded harness: a control unit, but only with a stapled Protean in it.</summary>
    private const string BondedHarness = "WGBondedHarness";

    private static readonly ResPath Migration = new("/migration.yml");

    /// <summary>A ship whose saved grid holds a paramedic control unit.</summary>
    private static readonly ResPath Odenta = new("/SharedMaps/_WG/OldVessels/odenta.yml");

    /// <summary>The harness is the only modsuit in the spawn menu.</summary>
    [Test]
    public async Task OnlyTheHarnessIsSpawnable()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var spawnable = server.ProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract && !p.HideSpawnMenu && p.ID != Harness && p.ID != BondedHarness && p.TryComp<ModSuitComponent>(out _, factory))
                .Select(p => p.ID)
                .ToList();

            Assert.That(spawnable, Is.Empty, "these control units can still be spawned; give them categories: [ HideSpawnMenu ]");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every control unit has a migration entry, pointing at an entity that exists or at null.</summary>
    [Test]
    public async Task ControlUnitsMigrate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ProtoMan;
        var factory = server.ResolveDependency<IComponentFactory>();
        var resources = server.ResolveDependency<IResourceManager>();

        await server.WaitAssertion(() =>
        {
            using var reader = resources.ContentFileReadText(Migration);
            var root = (MappingDataNode) DataNodeParser.ParseYamlStream(reader).First().Root;
            var migrations = new Dictionary<string, string>();
            foreach (var (key, value) in root)
            {
                if (value is ValueDataNode node)
                    migrations[key] = node.Value;
            }

            var units = protoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract && p.ID != Harness && p.ID != BondedHarness && p.TryComp<ModSuitComponent>(out _, factory))
                .Select(p => p.ID);

            Assert.Multiple(() =>
            {
                foreach (var unit in units)
                {
                    if (!migrations.TryGetValue(unit, out var target))
                    {
                        Assert.Fail($"{unit} has no entry in {Migration}");
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(target) || target == "null")
                        continue;

                    Assert.That(protoMan.TryIndex<EntityPrototype>(target, out var proto), $"{unit} migrates to missing entity {target}");
                    Assert.That(proto != null && proto.TryComp<ModSuitComponent>(out _, factory), Is.False, $"{unit} migrates to another control unit, {target}");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A ship saved with a control unit on it loads with the plating instead.</summary>
    [Test]
    public async Task SavedShipLoadsAPlating()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(map.MapId, Odenta, out var grid), Is.True);
            var onBoard = entities.AllEntities<MetaDataComponent>()
                .Where(e => entities.GetComponent<TransformComponent>(e).GridUid == grid!.Value.Owner)
                .ToList();

            Assert.Multiple(() =>
            {
                Assert.That(onBoard.Where(e => entities.HasComponent<ModSuitComponent>(e)), Is.Empty, "no control unit should load");
                Assert.That(onBoard.Any(e => entities.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "ModsuitPlatingParamedic"),
                    "the paramedic control unit should load as its plating");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>No loadout or starting gear hands out a control unit, but for the bonded harness to a character who bought one.</summary>
    [Test]
    public async Task NoGearHandsOutASuit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ProtoMan;
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var loadout in protoMan.EnumeratePrototypes<LoadoutPrototype>())
                {
                    // A bought bonded harness, gated on owning one.
                    var bought = loadout.Effects.OfType<WGOwnsBondedSuitLoadoutEffect>().Any();
                    Check($"loadout {loadout.ID}", loadout, bought);
                }

                foreach (var gear in protoMan.EnumeratePrototypes<StartingGearPrototype>())
                {
                    Check($"starting gear {gear.ID}", gear, false);
                }
            });
        });

        await pair.CleanReturnAsync();
        return;

        void Check(string source, IEquipmentLoadout gear, bool bought)
        {
            var items = gear.Equipment.Values.Concat(gear.Inhand).Concat(gear.Storage.Values.SelectMany(s => s));
            foreach (var item in items)
            {
                if (bought && item == BondedHarness)
                    continue;

                if (protoMan.TryIndex(item, out var proto) && proto.TryComp<ModSuitComponent>(out _, factory))
                    Assert.Fail($"{source} hands out {item}; modsuits come only from Proteans, so hand out its plating");
            }
        }
    }
}
