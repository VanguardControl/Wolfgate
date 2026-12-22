using System.Collections.Generic;
using System.Linq;
using Content.Server.Spawners.Components;
using Content.Server.Storage.Components;
using Content.Server.Thief.Components;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Containers;
using Content.Shared.EntityTable;
using Content.Shared.Examine;
using Content.Shared.Research.Prototypes;
using Content.Shared.Storage.Components;
using Content.Shared.Store;
using Content.Shared.Tag;
using Content.Shared.Thief;
using Content.Shared.VendingMachines;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Modsuits;

/// <summary>Checks modsuits can't be bought, printed or looted, and that the suits taken away left a plating behind.</summary>
[TestFixture]
public sealed class ModsuitLockTest
{
    private static readonly ProtoId<CargoProductPrototype> PlatingCrate = "WGModsuitKit";

    /// <summary>The items a suit is assembled from, besides its core.</summary>
    private static readonly string[] SuitParts =
        ["ModsuitShell", "ModsuitHelmet", "ModsuitChestplate", "ModsuitGauntlets", "ModsuitBoots"];

    /// <summary>Containers that still hold suits or cores. Nothing maps, sells or spawns them; the emergency-response gear change removes them.</summary>
    private static readonly string[] Unplaced =
    [
        "CrateScienceModsuitCoresFilled",
        "SuitStorageApocryphal", "SuitStorageInquisitory", "SuitStoragePraetorian",
        "SuitStorageResponsoryEngineering", "SuitStorageResponsoryJanitorial", "SuitStorageResponsoryLeader",
        "SuitStorageResponsoryMedical", "SuitStorageResponsorySecurity",
    ];

    /// <summary>Control units that were issued whole and never had a plating of their own.</summary>
    private static readonly EntProtoId[] IssuedSuits =
    [
        "ClothingModsuitUSSPVaryag", "ClothingModsuitUSSPZastavnik", "ClothingModsuitRogue", "ClothingModsuitVolta",
        "ClothingModsuitMercenary", "WGAsfClothingModsuitField", "WGAsfClothingModsuitAegis", "ClothingModsuitSyndicate",
        "ClothingModsuitSyndicateElite", "ClothingModsuitContractor", "ClothingModsuitCorporate",
    ];

    [Test]
    public async Task NothingHandsOutASuit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ProtoMan;
        var factory = server.ResolveDependency<IComponentFactory>();
        var tables = server.System<EntityTableSystem>();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var recipe in protoMan.EnumeratePrototypes<LatheRecipePrototype>())
                {
                    Check($"lathe recipe {recipe.ID}", recipe.Result);
                }

                foreach (var tech in protoMan.EnumeratePrototypes<TechnologyPrototype>())
                {
                    foreach (var unlock in tech.RecipeUnlocks)
                    {
                        Assert.That(protoMan.TryIndex(unlock, out var recipe), $"technology {tech.ID} unlocks missing recipe {unlock}");
                        Check($"technology {tech.ID}", recipe?.Result);
                    }
                }

                foreach (var product in protoMan.EnumeratePrototypes<CargoProductPrototype>())
                {
                    Check($"cargo product {product.ID}", product.Product);
                }

                foreach (var listing in protoMan.EnumeratePrototypes<ListingPrototype>())
                {
                    Check($"store listing {listing.ID}", listing.ProductEntity);
                }

                foreach (var inventory in protoMan.EnumeratePrototypes<VendingMachineInventoryPrototype>())
                {
                    foreach (var stock in new[] { inventory.StartingInventory, inventory.EmaggedInventory, inventory.ContrabandInventory })
                    {
                        foreach (var id in stock?.Keys ?? Enumerable.Empty<string>())
                        {
                            Check($"vending inventory {inventory.ID}", id);
                        }
                    }
                }

                foreach (var set in protoMan.EnumeratePrototypes<ThiefBackpackSetPrototype>())
                {
                    foreach (var id in set.Content)
                    {
                        Check($"selectable set {set.ID}", id);
                    }
                }

                foreach (var table in protoMan.EnumeratePrototypes<EntityTablePrototype>())
                {
                    foreach (var (id, _) in tables.ListSpawns(table))
                    {
                        Check($"entity table {table.ID}", id);
                    }
                }

                // Crates, lockers, selectors and random spawners, wherever they are placed.
                foreach (var proto in protoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || Unplaced.Contains(proto.ID) || IsSuit(proto))
                        continue;

                    Check($"entity {proto.ID}", proto.ID);
                }
            });
        });

        await pair.CleanReturnAsync();
        return;

        void Check(string source, EntProtoId? id)
        {
            if (id is { } root && FindSuit(root, new HashSet<string>()) is { } suit)
                Assert.Fail($"{source} hands out {suit}; modsuits come only from Proteans");
        }

        bool IsSuit(EntityPrototype proto)
        {
            return proto.TryComp<ModSuitComponent>(out _, factory)
                   || proto.TryComp<ModCoreComponent>(out _, factory)
                   || SuitParts.Contains(proto.ID);
        }

        // The first suit, part or core among an entity and everything it holds, turns into or spawns.
        string FindSuit(EntProtoId id, HashSet<string> seen)
        {
            if (!seen.Add(id) || !protoMan.TryIndex(id, out var proto))
                return null;

            if (IsSuit(proto))
                return proto.ID;

            return Contents(proto).Select(content => FindSuit(content, seen)).FirstOrDefault(found => found != null);
        }

        IEnumerable<EntProtoId> Contents(EntityPrototype proto)
        {
            var contents = new List<EntProtoId>();

            if (proto.TryComp<StorageFillComponent>(out var storage, factory))
                contents.AddRange(storage.Contents.Select(e => e.PrototypeId).OfType<EntProtoId>());

            if (proto.TryComp<SpawnItemsOnUseComponent>(out var package, factory))
                contents.AddRange(package.Items.Select(e => e.PrototypeId).OfType<EntProtoId>());

            if (proto.TryComp<ContainerFillComponent>(out var fill, factory))
                contents.AddRange(fill.Containers.Values.SelectMany(ids => ids).Select(id => new EntProtoId(id)));

            if (proto.TryComp<EntityTableContainerFillComponent>(out var tableFill, factory))
                contents.AddRange(tableFill.Containers.Values.SelectMany(t => tables.ListSpawns(t)).Select(s => s.spawn));

            if (proto.TryComp<ConditionalSpawnerComponent>(out var conditional, factory))
                contents.AddRange(conditional.Prototypes);

            if (proto.TryComp<RandomSpawnerComponent>(out var random, factory))
                contents.AddRange(random.Prototypes.Concat(random.RarePrototypes));

            if (proto.TryComp<EntityTableSpawnerComponent>(out var tableSpawner, factory))
                contents.AddRange(tables.ListSpawns(tableSpawner.Table).Select(s => s.spawn));

            if (proto.TryComp<ThiefUndeterminedBackpackComponent>(out var selector, factory))
                contents.AddRange(selector.PossibleSets.SelectMany(set => protoMan.Index(set).Content));

            return contents;
        }
    }

    [Test]
    public async Task IssuedSuitsHaveAPlating()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ProtoMan;

        await server.WaitAssertion(() =>
        {
            var patterns = protoMan.EnumeratePrototypes<ModPatternPrototype>().ToDictionary(p => p.Source);

            Assert.Multiple(() =>
            {
                foreach (var suit in IssuedSuits)
                {
                    Assert.That(patterns.TryGetValue(suit, out var pattern), $"{suit} has no pattern");
                    Assert.That(pattern?.Plating, Is.Not.Null, $"{suit}'s pattern has no plating");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EveryPlatingSaysWhatItIsFor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var factory = server.ResolveDependency<IComponentFactory>();
        var tags = server.System<TagSystem>();
        var examine = server.System<ExamineSystemShared>();

        await server.WaitAssertion(() =>
        {
            entMan.System<SharedMapSystem>().CreateMap(out var mapId);
            var coords = new MapCoordinates(0, 0, mapId);
            var human = entMan.SpawnEntity("MobHuman", coords);
            var hint = Loc.GetString("wg-protean-plating-hint");
            var entities = protoMan.EnumeratePrototypes<EntityPrototype>().Where(p => !p.Abstract).ToList();

            Assert.Multiple(() =>
            {
                foreach (var pattern in protoMan.EnumeratePrototypes<ModPatternPrototype>())
                {
                    if (pattern.Plating is not { } plating)
                        continue;

                    var items = entities.Where(e => e.TryComp<TagComponent>(out var tag, factory) && tags.HasTag(tag, plating)).ToList();
                    Assert.That(items, Has.Count.EqualTo(1), $"{pattern.ID}: one item should carry plating tag {plating}");

                    foreach (var item in items)
                    {
                        var spawned = entMan.SpawnEntity(item.ID, coords);
                        Assert.That(examine.GetExamineText(spawned, human).ToString(), Does.Contain(hint),
                            $"{item.ID} should show the plating hint on examine");
                        entMan.DeleteEntity(spawned);
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CargoSellsAPlatingCrate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ProtoMan;
        var factory = server.ResolveDependency<IComponentFactory>();
        var tags = server.System<TagSystem>();

        await server.WaitAssertion(() =>
        {
            var crate = protoMan.Index(protoMan.Index(PlatingCrate).Product);
            Assert.That(crate.Name, Is.EqualTo(Loc.GetString("wg-protean-plating-crate-name")));
            Assert.That(crate.Description, Is.EqualTo(Loc.GetString("wg-protean-plating-crate-desc")));

            var civilian = protoMan.EnumeratePrototypes<ModPatternPrototype>()
                .Where(p => p.Civilian)
                .Select(p => p.Plating)
                .OfType<ProtoId<TagPrototype>>()
                .ToList();

            Assert.That(crate.TryComp<StorageFillComponent>(out var fill, factory));
            var contents = fill.Contents.Select(e => e.PrototypeId).OfType<EntProtoId>().ToList();
            Assert.That(contents, Has.Count.EqualTo(4));
            Assert.That(contents.All(id => protoMan.Index(id).TryComp<TagComponent>(out var tag, factory) && civilian.Any(c => tags.HasTag(tag, c))),
                "the crate should hold only civilian platings");
        });

        await pair.CleanReturnAsync();
    }
}
