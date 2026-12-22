#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._NF.Shipyard.Components;
using Content.Server.Station.Systems;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.CaelEngineers;

/// <summary>The Caelestinus Engineer's gear, ship voucher and access.</summary>
[TestFixture]
public sealed class WGCaelEngineerTest
{
    private const string Job = "WGCaelEngineer";

    private static readonly (string Slot, string Item)[] Worn =
    [
        ("id", "WGCaelEngineerPDA"),
        ("belt", "ClothingBeltUtilityEngineering"),
        ("gloves", "ClothingHandsGlovesColorYellow"),
    ];

    private static readonly string[] Carried =
    [
        "ShipRepairDeviceRecharging", "trayScanner", "EncryptionKeyService", "EncryptionKeyEngineering", "WGShipVoucherCaelEngineer",
    ];

    /// <summary>Lock, then whether the engineer, the Overseer and a Caelestinus worker open it.</summary>
    private static readonly (string Target, bool Engineer, bool Overseer, bool Worker)[] Locks =
    [
        ("WGAirlockCaelEngineeringLocked", true, true, false),
        ("WGAirlockHeavyCaelTelecomsLocked", true, true, false),
        ("WGLockerCaelEngineerFilled", true, true, false),
        ("AirlockFrontierLocked", true, true, true),
        ("AirlockFrontierCommandLocked", false, true, false),
    ];

    [Test]
    public async Task SpawnsWithItsTools()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var inventory = server.System<InventorySystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var mob = server.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, new ProtoId<JobPrototype>(Job),
                HumanoidCharacterProfile.DefaultWithSpecies(), null);
            foreach (var (slot, item) in Worn)
            {
                Assert.That(inventory.TryGetSlotEntity(mob, slot, out var worn), Is.True, $"Nothing in {slot}.");
                Assert.That(Id(em, worn!.Value), Is.EqualTo(item), $"The wrong item in {slot}.");
            }

            foreach (var slot in new[] { "jumpsuit", "shoes", "ears" })
                Assert.That(inventory.TryGetSlotEntity(mob, slot, out _), Is.True, $"Nothing in {slot}.");

            Assert.That(inventory.TryGetSlotEntity(mob, "back", out var bag), Is.True);
            var stored = em.GetComponent<StorageComponent>(bag!.Value).Container.ContainedEntities.Select(uid => Id(em, uid)).ToList();
            Assert.That(Carried, Is.SubsetOf(stored));

            var loose = new List<string?>();
            var children = em.GetComponent<TransformComponent>(map.Grid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (child != mob && em.HasComponent<ItemComponent>(child))
                    loose.Add(Id(em, child));
            }

            Assert.That(loose, Is.Empty, "Starting items were left on the floor.");
            em.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OpensThePlantRoomsAndNoOffices()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var access = server.System<AccessReaderSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var engineer = em.SpawnAttachedTo("WGCaelEngineerIDCard", map.GridCoords);
            var overseer = em.SpawnAttachedTo("SrIDCard", map.GridCoords);
            var worker = em.SpawnAttachedTo("CCServiceWorkerIDCard", map.GridCoords);
            foreach (var (target, engineerOpens, overseerOpens, workerOpens) in Locks)
            {
                var locked = em.SpawnAttachedTo(target, map.GridCoords);
                Assert.Multiple(() =>
                {
                    Assert.That(access.IsAllowed(engineer, locked), Is.EqualTo(engineerOpens), $"Engineer at {target}.");
                    Assert.That(access.IsAllowed(overseer, locked), Is.EqualTo(overseerOpens), $"Overseer at {target}.");
                    Assert.That(access.IsAllowed(worker, locked), Is.EqualTo(workerOpens), $"Worker at {target}.");
                });
                em.DeleteEntity(locked);
            }

            // The ID console only hands out access the Overseer's own card holds.
            Assert.That(em.GetComponent<AccessComponent>(overseer).Tags.Select(tag => tag.Id), Does.Contain("WGCaelestinusEngineering"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task VoucherBuysOneSandbox()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var voucher = server.ProtoMan.Index<EntityPrototype>("WGShipVoucherCaelEngineer");
            Assert.That(voucher.TryComp<ShipyardVoucherComponent>(out var comp, server.EntMan.ComponentFactory), Is.True);
            Assert.That(comp!.Vessels.Select(vessel => vessel.Id), Is.EquivalentTo(new[] { "Sandbox" }));
            Assert.That(comp.RedemptionsLeft, Is.EqualTo(1u));
            Assert.That(server.ProtoMan.HasIndex<VesselPrototype>("Sandbox"), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    private static string? Id(IEntityManager em, EntityUid uid)
    {
        return em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
    }
}