using System.Collections.Generic;
using System.Linq;
using Content.Server.Cargo.Systems;
using Content.Shared._WG.Gags;
using Content.Shared.Actions;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Light.Components;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Toggleable;
using Content.Shared.VendingMachines;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.CompositeSoftSuit;

/// <summary>Checks that the deployable helmet follows its suit's selected colours.</summary>
[TestFixture]
public sealed class CompositeSoftSuitTest
{
    [Test]
    public async Task AvailableInWearableJobLoadouts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var excluded = new HashSet<string>
        {
            "JobBorg", "JobStationAi", "JobPdvBorg", "JobTsfBorg", "JobWGViperBorg",
            "JobSecurityCadet", "JobSecurityGuard", "JobPDVTarkhan", "JobPdvInfantry",
            "JobTsfMarsoc", "JobTsfInfantry",
        };
        var testRoles = new HashSet<string> { "JobLoadoutTester", "JobWGBiotypeTester", "JobWGSynthManualTester" };

        await server.WaitAssertion(() =>
        {
            var checkedRoles = 0;
            foreach (var role in proto.EnumeratePrototypes<RoleLoadoutPrototype>())
            {
                if (!role.ID.StartsWith("Job") || testRoles.Contains(role.ID) || !proto.HasIndex<JobPrototype>(role.ID[3..]))
                    continue;

                var matchingGroups = role.Groups.Select(id => proto.Index(id))
                    .Where(group => group.Loadouts.Any(id => id.Id == "WGContractorClothingOuterCompositeSoftSuit") ||
                        group.Subgroups.Any(id => proto.Index(id).Loadouts.Any(loadout => loadout.Id == "WGContractorClothingOuterCompositeSoftSuit")))
                    .ToList();

                if (excluded.Contains(role.ID))
                {
                    Assert.That(matchingGroups, Is.Empty, role.ID);
                    continue;
                }

                checkedRoles++;
                Assert.That(matchingGroups, Has.Count.EqualTo(1), role.ID);
                Assert.That(matchingGroups[0].Hidden, Is.False, role.ID);
                Assert.That(matchingGroups[0].MaxLimit, Is.EqualTo(1), role.ID);
            }

            Assert.That(checkedRoles, Is.GreaterThan(0));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AstroVendStocksSuitAtRequestedPrice()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;

        await server.WaitAssertion(() =>
        {
            const string suit = "WGClothingOuterCompositeSoftSuit";
            foreach (var inventory in new[] { "AstroVendInventory", "AstroVendPOIInventory" })
            {
                Assert.That(proto.Index<VendingMachineInventoryPrototype>(inventory).StartingInventory[suit],
                    Is.GreaterThan(0), inventory);
            }

            var price = server.EntMan.System<PricingSystem>().GetEstimatedVendPrice(proto.Index<EntityPrototype>(suit));
            Assert.That(price, Is.EqualTo(4000));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HelmetFollowsSuitColors()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var toggle = entities.System<ToggleableClothingSystem>();
        var gags = entities.System<SharedWGGagsSystem>();

        await server.WaitAssertion(() =>
        {
            var wearer = entities.SpawnEntity("MobHuman", map.GridCoords);
            var suit = entities.SpawnEntity("WGClothingOuterCompositeSoftSuit", map.GridCoords);
            var helmet = toggle.GetAttachedClothingsList(suit)!.Single();
            var suitColors = entities.GetComponent<WGGagsComponent>(suit);
            var helmetColors = entities.GetComponent<WGGagsComponent>(helmet);
            Assert.That(suitColors.Colors, Has.Count.EqualTo(3));
            Assert.That(helmetColors.Colors, Is.EqualTo(suitColors.Colors));

            var picked = new List<Color> { Color.FromHex("#2277AA"), Color.FromHex("#CCBB44"), Color.FromHex("#DD3377") };
            Assert.That(inventory.TryEquip(wearer, suit, "outerClothing", silent: true, force: true), Is.True);
            var loadout = server.ProtoMan.Index<LoadoutPrototype>("WGContractorClothingOuterCompositeSoftSuit");
            gags.ApplyLoadout(wearer, loadout, new Loadout { WGGagsColors = picked });
            Assert.That(helmetColors.Colors, Is.EqualTo(picked));

            entities.EventBus.RaiseLocalEvent(suit, new ToggleClothingEvent { Performer = wearer });
            Assert.That(inventory.TryGetSlotEntity(wearer, "head", out var worn), Is.True);
            Assert.That(worn, Is.EqualTo(helmet));

            picked[0] = Color.FromHex("#11AA55");
            picked[2] = Color.FromHex("#8844EE");
            gags.SetColors(suit, picked);
            Assert.That(helmetColors.Colors, Is.EqualTo(picked));

            entities.EventBus.RaiseLocalEvent(suit, new ToggleClothingEvent { Performer = wearer });
            Assert.That(inventory.TryGetSlotEntity(wearer, "head", out _), Is.False);
            Assert.That(helmetColors.Colors, Is.EqualTo(picked));
            Assert.That(entities.HasComponent<ToggleableClothingComponent>(suit), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HelmetLightHasWearerAction()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var toggle = entities.System<ToggleableClothingSystem>();
        var actions = entities.System<SharedActionsSystem>();

        await server.WaitAssertion(() =>
        {
            var wearer = entities.SpawnEntity("MobHuman", map.GridCoords);
            var suit = entities.SpawnEntity("WGClothingOuterCompositeSoftSuit", map.GridCoords);
            var helmet = toggle.GetAttachedClothingsList(suit)!.Single();
            var light = entities.GetComponent<PointLightComponent>(helmet);
            var handheld = entities.GetComponent<HandheldLightComponent>(helmet);
            Assert.That(light.Enabled, Is.False);
            Assert.That(light.Color, Is.EqualTo(Color.White));

            Assert.That(inventory.TryEquip(wearer, suit, "outerClothing", silent: true, force: true), Is.True);
            entities.EventBus.RaiseLocalEvent(suit, new ToggleClothingEvent { Performer = wearer });
            Assert.That(handheld.ToggleActionEntity, Is.Not.Null);
            Assert.That(actions.GetActions(wearer).Select(action => action.Id), Does.Contain(handheld.ToggleActionEntity!.Value));

            var action = new ToggleActionEvent { Performer = wearer };
            entities.EventBus.RaiseLocalEvent(helmet, action);
            Assert.That(action.Handled, Is.True);
            Assert.That(light.Enabled, Is.True);

            action = new ToggleActionEvent { Performer = wearer };
            entities.EventBus.RaiseLocalEvent(helmet, action);
            Assert.That(action.Handled, Is.True);
            Assert.That(light.Enabled, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HelmetWornLayersUseMatchingSlots()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entities = client.EntMan;

        await client.WaitAssertion(() =>
        {
            var wearer = entities.SpawnEntity("MobHuman", MapCoordinates.Nullspace);
            var helmet = entities.SpawnEntity("WGClothingHeadHelmetCompositeSoftSuit", MapCoordinates.Nullspace);
            var suit = entities.SpawnEntity("WGClothingOuterCompositeSoftSuit", MapCoordinates.Nullspace);
            var colors = new List<Color> { Color.FromHex("#2277AA"), Color.FromHex("#CCBB44"), Color.FromHex("#DD3377") };
            entities.System<Content.Client._WG.Gags.WGGagsSystem>().SetColors(helmet, colors);
            entities.System<Content.Client._WG.Gags.WGGagsSystem>().SetColors(suit, colors);

            var suitVisuals = new GetEquipmentVisualsEvent(wearer, "outerClothing");
            entities.EventBus.RaiseLocalEvent(suit, suitVisuals);
            Assert.That(suitVisuals.Layers.Select(layer => layer.Item2.State),
                Is.EqualTo(new[] { "equipped-OUTERCLOTHING-1-c1", "equipped-OUTERCLOTHING-2-c2", "equipped-OUTERCLOTHING-3-c3" }));
            Assert.That(suitVisuals.Layers.Select(layer => layer.Item2.Color), Is.EqualTo(colors));

            var visuals = new GetEquipmentVisualsEvent(wearer, "head");
            entities.EventBus.RaiseLocalEvent(helmet, visuals);
            Assert.That(visuals.Layers.Select(layer => layer.Item2.State),
                Is.EqualTo(new[] { "equipped-HELMET-1-c1", "equipped-HELMET-3-c3" }));
            Assert.That(visuals.Layers.Select(layer => layer.Item2.Color), Is.EqualTo(new[] { colors[0], colors[2] }));
            entities.DeleteEntity(wearer);
            entities.DeleteEntity(helmet);
            entities.DeleteEntity(suit);
        });

        await pair.CleanReturnAsync();
    }
}
