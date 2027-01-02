using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Kinesis;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Surge and Ebb: who and what they move, how far, and what stops them.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicSurgeSystem))]
public sealed class WGPsionicSurgeTest
{
    private static readonly ProtoId<WGPsionicPowerPrototype> Surge = "WGPsionicSurge";
    private static readonly ProtoId<WGPsionicPowerPrototype> Ebb = "WGPsionicEbb";

    [Test]
    public async Task SurgeFlingsBackWhateverIsLooseInTheWay()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var transform = server.System<SharedTransformSystem>();
        EntityUid esper = default, near = default, far = default, machine = default, item = default, seated = default;
        EntityUid beside = default, behind = default, sheltered = default, booted = default;
        var fallen = false;
        var toppled = false;
        await server.WaitAssertion(() =>
        {
            Floor(server, map);
            var ent = psionics.MakePsion(entMan.Spawn("MobHuman", At(map, 0f)), 4, "WGPsionicKinesis").Value;
            esper = ent.Owner;
            Assert.That(ent.Comp.Powers, Does.Contain(Surge).And.Contain(Ebb));
            near = entMan.Spawn("MobHuman", At(map, 1f));
            far = entMan.Spawn("MobHuman", At(map, 7f, 1f));
            machine = entMan.Spawn("MobIPC", At(map, 3f, 1f));
            item = entMan.Spawn("Crowbar", At(map, 6.2f, 0.2f));
            var chair = entMan.Spawn("Chair", At(map, 5f));
            seated = entMan.Spawn("MobHuman", At(map, 5f));
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(seated, seated, chair));
            booted = entMan.Spawn("MobHuman", At(map, 2f, 1f));
            var boots = entMan.Spawn("ClothingShoesBootsMag", At(map, 2f, 1f));
            Assert.That(server.System<InventorySystem>().TryEquip(booted, boots, "shoes", force: true));
            Assert.That(server.System<ItemToggleSystem>().TryActivate(boots));
            beside = entMan.Spawn("MobHuman", At(map, 3f, 3f));
            behind = entMan.Spawn("MobHuman", At(map, -2f));

            // One lane is walled off, and the others run on past it.
            entMan.Spawn("WallSolid", At(map, 4f, -1f));
            sheltered = entMan.Spawn("MobHuman", At(map, 6f, -1f));
            psionics.SetHolds(ent, 4);
            Assert.That(psionics.TryCast(ent, Surge, null, transform.ToCoordinates(At(map, 6f, 0.3f))));
            Assert.That(ent.Comp.Holds, Is.EqualTo(1), "Three Focus.");
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 0.6f));
        await server.WaitPost(() =>
        {
            fallen = server.System<StandingStateSystem>().IsDown(near);
            toppled = server.System<StandingStateSystem>().IsDown(booted);
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 1.4f));
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(fallen, "It didn't put anyone down.");
                Assert.That(toppled, "Magboots kept somebody on their feet.");
                Assert.That(X(booted), Is.EqualTo(2f).Within(0.2f), "Magboots let go of the deck.");
                Assert.That(X(near), Is.InRange(3.5f, 5.6f), "Near the Esper it throws four tiles.");
                Assert.That(X(far), Is.InRange(8.2f, 10.2f), "At the far end it throws two.");
                Assert.That(X(machine), Is.GreaterThan(5f), "A machine is as loose as anybody.");
                Assert.That(X(item), Is.GreaterThan(8f), "It left a crowbar lying.");
                Assert.That(X(seated), Is.EqualTo(5f).Within(0.2f), "It moved somebody in a seat.");
                Assert.That(X(beside), Is.EqualTo(3f).Within(0.2f), "It is three tiles wide.");
                Assert.That(X(behind), Is.EqualTo(-2f).Within(0.2f), "It went backwards.");
                Assert.That(X(sheltered), Is.EqualTo(6f).Within(0.2f), "It went through a wall.");
                Assert.That(X(esper), Is.EqualTo(0f).Within(0.2f), "It moved the Esper.");
            });
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 1.5f));
        await server.WaitAssertion(() => Assert.That(entMan.Count<WGPsionicSurgeComponent>(), Is.Zero, "The wave never ended."));
        await pair.CleanReturnAsync();
        return;

        float X(EntityUid uid) => transform.GetMapCoordinates(uid).Position.X - 0.5f;
    }

    [Test]
    public async Task AWallHurts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var transform = server.System<SharedTransformSystem>();
        EntityUid ahead = default;
        await server.WaitAssertion(() =>
        {
            Floor(server, map);
            var ent = psionics.MakePsion(entMan.Spawn("MobHuman", At(map, 0f)), 4, "WGPsionicKinesis").Value;
            ahead = entMan.Spawn("MobHuman", At(map, 2f));
            for (var y = -2; y <= 2; y++)
                entMan.Spawn("WallSolid", At(map, 4f, y));
            psionics.SetHolds(ent, 3);
            Assert.That(psionics.TryCast(ent, Surge, null, transform.ToCoordinates(At(map, 3f))));
            var wave = entMan.EntityQuery<WGPsionicSurgeComponent>().Single();
            Assert.That(wave.Reaches, Is.All.EqualTo(3.5f).Within(0.05f), "Every lane should end at the wall.");
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 1.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(transform.GetMapCoordinates(ahead).Position.X - 0.5f, Is.InRange(2.3f, 3.6f));
            var hurt = entMan.GetComponent<DamageableComponent>(ahead).Damage.DamageDict["Blunt"].Float();
            Assert.That(hurt, Is.InRange(1f, 12f), "A wall should hurt a little.");

            // Face to face with a wall there is nowhere for it to go, and nothing is spent.
            var other = psionics.MakePsion(entMan.Spawn("MobHuman", At(map, 3.2f)), 4, "WGPsionicKinesis").Value;
            psionics.SetHolds(other, 3);
            Assert.That(psionics.TryCast(other, Surge, null, transform.ToCoordinates(At(map, 6f))), Is.False);
            Assert.That(other.Comp.Holds, Is.EqualTo(3));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EbbBringsThemToTheEspersFeet()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var transform = server.System<SharedTransformSystem>();
        EntityUid esper = default, far = default, near = default, item = default, behind = default;
        await server.WaitAssertion(() =>
        {
            Floor(server, map);
            var ent = psionics.MakePsion(entMan.Spawn("MobHuman", At(map, 0f)), 4, "WGPsionicKinesis").Value;
            esper = ent.Owner;
            far = entMan.Spawn("MobHuman", At(map, 7f, 1f));
            near = entMan.Spawn("MobHuman", At(map, 3f, -1f));
            item = entMan.Spawn("Crowbar", At(map, 5f, 0f));
            behind = entMan.Spawn("MobHuman", At(map, -2f));
            psionics.SetHolds(ent, 4);
            Assert.That(psionics.TryCast(ent, Ebb, null, transform.ToCoordinates(At(map, 6f))));
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2.2f));
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Away(far), Is.LessThan(2f), "The far one wasn't brought all the way.");
                Assert.That(Away(near), Is.LessThan(2f), "The near one wasn't brought.");
                Assert.That(Away(item), Is.LessThan(2f), "It left a crowbar lying.");
                Assert.That(Away(behind), Is.EqualTo(2f).Within(0.3f), "It took somebody from behind.");
            });
        });
        await pair.CleanReturnAsync();
        return;

        float Away(EntityUid uid) => (transform.GetWorldPosition(uid) - transform.GetWorldPosition(esper)).Length();
    }

    /// <summary>A floor with air and gravity, from three tiles behind the Esper to twelve ahead.</summary>
    private static void Floor(RobustIntegrationTest.ServerIntegrationInstance server, TestMapData map)
    {
        server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
        var maps = server.System<SharedMapSystem>();
        for (var x = -3; x <= 12; x++)
        for (var y = -4; y <= 4; y++)
            maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
        var gravity = server.EntMan.EnsureComponent<GravityComponent>(map.Grid);
        gravity.Inherent = true;
        gravity.Enabled = true;
    }

    private static MapCoordinates At(TestMapData map, float x, float y = 0f)
    {
        return new MapCoordinates(new Vector2(0.5f + x, 0.5f + y), map.MapId);
    }
}
