using Content.Server._WG.PrisonerBags;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Storage.Components;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Foldable;
using Content.Shared.Lock;
using Content.Shared.Movement.Events;
using Content.Shared.VendingMachines;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.PrisonerBags;

/// <summary>Checks prisoner-bag restraints and sealed air.</summary>
[TestFixture]
public sealed class PrisonerBagTest
{
    [Test]
    public async Task RestraintsAndAir()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var fold = entities.System<FoldableSystem>();
        var storage = entities.System<EntityStorageSystem>();
        var locks = entities.System<LockSystem>();
        EntityUid bag = default;
        EntityUid prisoner = default;
        EntityUid guard = default;

        await server.WaitAssertion(() =>
        {
            Assert.That(server.ProtoMan.Index(new ProtoId<VendingMachineInventoryPrototype>("SecTechInventory"))
                .StartingInventory["WGPrisonerBagFolded"], Is.GreaterThan(0));
            bag = entities.SpawnEntity("WGPrisonerBagFolded", map.GridCoords);
            guard = entities.SpawnEntity("MobHuman", map.GridCoords);
            prisoner = entities.SpawnEntity("MobHuman", map.GridCoords);
            var bagComp = entities.GetComponent<WGPrisonerBagComponent>(bag);
            var foldComp = entities.GetComponent<FoldableComponent>(bag);
            var storageComp = entities.GetComponent<EntityStorageComponent>(bag);
            Assert.That(bagComp.BreakoutTime, Is.EqualTo(240));
            Assert.That(locks.TryLock(bag, guard, skipDoAfter: true), Is.False);
            Assert.That(fold.TrySetFolded(bag, foldComp, false), Is.True);
            Assert.That(storage.TryOpenStorage(guard, bag), Is.True);
            Assert.That(locks.TryLock(bag, guard, skipDoAfter: true), Is.False);
            storage.CloseStorage(bag);
            if (!storageComp.Contents.Contains(prisoner))
            {
                storage.EmptyContents(bag);
                Assert.That(storage.Insert(prisoner, bag), Is.True);
            }

            Assert.That(entities.System<AtmosphereSystem>().GetContainingMixture(prisoner), Is.SameAs(storageComp.Air));
            Assert.That(storageComp.Air.Pressure, Is.EqualTo(Atmospherics.OneAtmosphere).Within(0.01));
            Assert.That(storageComp.Air.GetMoles(Gas.Oxygen) / storageComp.Air.TotalMoles, Is.EqualTo(0.21).Within(0.001));
            Assert.That(locks.TryLock(bag, prisoner, skipDoAfter: true), Is.False);
            Assert.That(locks.TryLock(bag, guard, skipDoAfter: true), Is.True);
            Assert.That(storage.TryOpenStorage(guard, bag), Is.False);
            Assert.That(fold.TrySetFolded(bag, foldComp, true), Is.False);
            storageComp.Air.AdjustMoles(Gas.CarbonDioxide, 5);
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var storageComp = entities.GetComponent<EntityStorageComponent>(bag);
            Assert.That(storageComp.Air.GetMoles(Gas.CarbonDioxide), Is.Zero);
            storage.OpenStorage(bag);
            Assert.That(entities.GetComponent<LockComponent>(bag).Locked, Is.False);
            Assert.That(storageComp.Airtight, Is.False);
            Assert.That(storageComp.Air.TotalMoles, Is.Zero);
            Assert.That(storageComp.Contents.Contains(prisoner), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OccupantCanEscapeCinchedBag()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var storage = entities.System<EntityStorageSystem>();
        var locks = entities.System<LockSystem>();
        EntityUid bag = default;
        EntityUid prisoner = default;

        await server.WaitAssertion(() =>
        {
            bag = entities.SpawnEntity("WGPrisonerBag", map.GridCoords);
            prisoner = entities.SpawnEntity("MobHuman", map.GridCoords);
            var guard = entities.SpawnEntity("MobHuman", map.GridCoords);
            var comp = entities.GetComponent<WGPrisonerBagComponent>(bag);
            comp.BreakoutTime = 0.5f;
            Assert.That(storage.Insert(prisoner, bag), Is.True);
            Assert.That(locks.TryLock(bag, guard, skipDoAfter: true), Is.True);
            var movement = new ContainerRelayMovementEntityEvent(prisoner);
            entities.EventBus.RaiseLocalEvent(bag, ref movement);
            Assert.That(comp.Resisting, Is.True);
        });

        await server.WaitAssertion(() =>
        {
            var comp = entities.GetComponent<WGPrisonerBagComponent>(bag);
            Assert.That(storage.Remove(prisoner, bag), Is.True);
            Assert.That(comp.Resisting, Is.False);
            Assert.That(storage.Insert(prisoner, bag), Is.True);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(1));
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<EntityStorageComponent>(bag).Open, Is.False);
            Assert.That(entities.GetComponent<LockComponent>(bag).Locked, Is.True);
            var movement = new ContainerRelayMovementEntityEvent(prisoner);
            entities.EventBus.RaiseLocalEvent(bag, ref movement);
            Assert.That(entities.GetComponent<WGPrisonerBagComponent>(bag).Resisting, Is.True);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(1));
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<EntityStorageComponent>(bag).Open, Is.True);
            Assert.That(entities.GetComponent<LockComponent>(bag).Locked, Is.False);
            Assert.That(entities.GetComponent<EntityStorageComponent>(bag).Contents.Contains(prisoner), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
