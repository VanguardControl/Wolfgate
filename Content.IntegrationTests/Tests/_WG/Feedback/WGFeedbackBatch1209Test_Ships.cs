#nullable enable
using Content.Server._NF.StationEvents.Components;
using Content.Server._WG.Drydock;
using Content.Server._WG.ShipShields;
using System.Collections.Generic;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Ship reports from the 2026-12-09 feedback export.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1209ShipsTest
{
    /// <summary>#1999: a gun that can't be wrenched is scrapped by a hull break, not packed into a flatpack nobody can move.</summary>
    [Test]
    public async Task UnanchorableGunsAreNotSalvagedWholeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var drydock = server.System<WGDrydockSystem>();
            var adsOnly = server.EntMan.SpawnEntity("WeaponTurretHarbringer", map.GridCoords);
            var wrenchable = server.EntMan.SpawnEntity("WeaponTurretSunder", map.GridCoords);

            Assert.Multiple(() =>
            {
                Assert.That(drydock.IsSalvagedWhole(adsOnly), Is.False, "An unanchorable gun was packed whole.");
                Assert.That(drydock.IsSalvagedWhole(wrenchable), Is.True, "A wrenchable gun was not packed whole.");
                var scrap = WGDrydockSystem.ScrappedGunMaterials(
                    server.EntMan.GetComponent<HardpointAnchorableOnlyComponent>(adsOnly).CompatibleSizes);
                Assert.That(scrap.GetValueOrDefault("Steel") > 0 && scrap.GetValueOrDefault("Plasteel") > 0, Is.True,
                    "A scrapped gun with no construction yields no metal.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1898: the Leviathan's guns heat it at 15% of their damage, and no other hull's fire heat changes.</summary>
    [Test]
    public async Task LeviathanFireHeatTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var factory = server.EntMan.ComponentFactory;
            var name = factory.GetComponentName<WGShipFireHeatComponent>();
            // On the vessel, so a purchase, an encounter and an admin or arena spawn all carry it.
            var leviathan = server.ProtoMan.Index<VesselPrototype>("Leviathan").AddComponents;
            Assert.That(leviathan.TryGetValue(name, out var entry), Is.True, "The Leviathan has no fire heat of its own.");
            Assert.That(((WGShipFireHeatComponent) entry!.Component).DamageShare, Is.EqualTo(0.15f).Within(0.001f));

            foreach (var vessel in server.ProtoMan.EnumeratePrototypes<VesselPrototype>())
            {
                if (vessel.ID != "Leviathan")
                    Assert.That(vessel.AddComponents.ContainsKey(name), Is.False, $"{vessel.ID} has the Leviathan's fire heat.");
            }

            foreach (var gameMap in server.ProtoMan.EnumeratePrototypes<GameMapPrototype>())
            {
                foreach (var station in gameMap.Stations.Values)
                {
                    Assert.That(station.gridComponents.ContainsKey(name), Is.False, $"{gameMap.ID} has the Leviathan's fire heat.");
                }
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1858: scrap derelicts are breakable; the bluespace loot events still mark their grids.</summary>
    [Test]
    public async Task ScrapDerelictsStayBreakableTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var factory = server.EntMan.ComponentFactory;
            var breakable = factory.GetComponentName<WGBreakableEventGridsComponent>();
            Assert.Multiple(() =>
            {
                Assert.That(server.ProtoMan.Index<EntityPrototype>("BluespaceSalvage").Components.ContainsKey(breakable), Is.True,
                    "Scrap derelicts are marked as event grids.");
                foreach (var id in new[] { "BluespaceCacheError", "BluespaceVaultError", "BluespaceSyndicateFTLInterception" })
                {
                    var proto = server.ProtoMan.Index<EntityPrototype>(id);
                    Assert.That(proto.Components.ContainsKey(factory.GetComponentName<BluespaceErrorRuleComponent>()), Is.True, id);
                    Assert.That(proto.Components.ContainsKey(breakable), Is.False, $"{id} grids became breakable.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
