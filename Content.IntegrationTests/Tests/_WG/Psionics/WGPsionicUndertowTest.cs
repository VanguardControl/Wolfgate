using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Noise;
using Content.Server._WG.Performance;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._Crescent.SpaceBiomes;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.Atmos;
using Content.Shared.Damage.Components;
using Content.Shared.Light.Components;
using Content.Shared.Physics;
using Content.Shared.Stunnable;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The Undertow: Look, Sink and the layer only psions see, what passes through the sunk, and the Deep.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicUndertowSystem))]
public sealed class WGPsionicUndertowTest
{
    private const string Hush = "WGPsionicHush";

    [Test]
    public async Task SinkHidesFromBystandersCostsAHoldAndRisesFree()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var undertow = server.System<WGPsionicUndertowSystem>();
        var psion = EntityUid.Invalid;
        var bystander = EntityUid.Invalid;
        WGPsionComponent comp = default!;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            psion = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(400f, 400f), map.MapId));
            bystander = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(402f, 400f), map.MapId));
            var ent = psionics.MakePsion(psion, 1, Hush).Value;
            comp = ent.Comp;
            psionics.SetHolds(ent, 2);
            Assert.That(comp.Powers, Does.Contain((Robust.Shared.Prototypes.ProtoId<WGPsionicPowerPrototype>) WGPsionicUndertowSystem.Sink));
            Assert.That(psionics.TryCast(ent, WGPsionicUndertowSystem.Sink, null, null), "a psion with Holds couldn't sink.");
            Assert.That(comp.Holds, Is.EqualTo(1), "sinking didn't cost one Hold.");
            Assert.That(undertow.IsSunk(psion));
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            var layer = entMan.GetComponent<VisibilityComponent>(psion).Layer;
            Assert.That(layer & WGPsionics.UndertowLayer, Is.Not.Zero, "the sunk aren't on the Undertow's layer.");
            Assert.That(layer & 1, Is.Zero, "the sunk are still on the ordinary layer.");
            Assert.That(entMan.GetComponent<EyeComponent>(bystander).VisibilityMask & WGPsionics.UndertowLayer, Is.Zero, "a bystander's eye sees the Undertow.");
            Assert.That(entMan.GetComponent<EyeComponent>(psion).VisibilityMask & WGPsionics.UndertowLayer, Is.Not.Zero, "a psion's eye doesn't see the Undertow.");

            // Using it again starts the rise and costs nothing.
            Assert.That(psionics.TryCast((psion, comp), WGPsionicUndertowSystem.Sink, null, null), Is.False);
            Assert.That(undertow.IsSunk(psion), "the rise should take half a second.");
            Assert.That(psionics.TryCast((psion, comp), "WGPsionicHush", null, null), Is.False, "a sunk psion used a power that needs the surface.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 1f));
        await server.WaitAssertion(() =>
        {
            Assert.That(undertow.IsSunk(psion), Is.False, "they never rose.");
            Assert.That(comp.Holds, Is.EqualTo(1), "rising cost a Hold.");
            var layer = entMan.GetComponent<VisibilityComponent>(psion).Layer;
            Assert.That(layer & 1, Is.Not.Zero, "the risen aren't back on the ordinary layer.");
            Assert.That(layer & WGPsionics.UndertowLayer, Is.Zero);

            // Look is free and lasts until a stun.
            Assert.That(psionics.TryCast((psion, comp), WGPsionicUndertowSystem.Look, null, null), "Look failed.");
            Assert.That(undertow.IsLooking(psion));
            Assert.That(comp.Holds, Is.EqualTo(1), "Look cost a Hold.");
            server.System<SharedStunSystem>().TryStun(psion, TimeSpan.FromSeconds(1), true);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(undertow.IsLooking(psion), Is.False, "a stun didn't end Look.");
            entMan.DeleteEntity(psion);
            entMan.DeleteEntity(bystander);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A Handler beside somebody sunk is sent none of their footsteps; another psion hears them.</summary>
    [Test]
    public async Task OnlyPsionsHearTheSunk()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var light = server.System<WGLightSoundSystem>();
        var psion = EntityUid.Invalid;
        var handler = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            psion = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(400f, 400f), map.MapId));
            handler = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(402f, 400f), map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, handler);
            server.CfgMan.SetCVar(CVars.NetPVS, true);
        });
        await pair.RunTicksSync(5);

        try
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(light.AnyoneNear(psion), "a psion on the surface isn't heard.");
                var ent = psionics.MakePsion(psion, 1, Hush).Value;
                psionics.SetHolds(ent, 2);
                Assert.That(psionics.TryCast(ent, WGPsionicUndertowSystem.Sink, null, null), "a psion with Holds couldn't sink.");
            });
            await pair.RunTicksSync(5);

            await server.WaitAssertion(() =>
            {
                Assert.That(light.AnyoneNear(psion), Is.False, "a bystander hears somebody they can't see.");
                psionics.MakePsion(handler, 1, "WGPsionicKinesis");
            });
            await pair.RunTicksSync(5);

            await server.WaitAssertion(() =>
                Assert.That(light.AnyoneNear(psion), "a psion can't hear the sunk they can see."));
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(CVars.NetPVS, false);
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
                entMan.DeleteEntity(psion);
                entMan.DeleteEntity(handler);
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShotsPassThroughTheSunkAndWallsStopThem()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var transforms = server.System<SharedTransformSystem>();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var sunk = EntityUid.Invalid;
        var bullet = EntityUid.Invalid;
        var walker = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            sunk = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(400f, 400f), map.MapId));
            entMan.AddComponent<WGPsionicSunkComponent>(sunk);

            // A beam is a ray: it finds nothing where the sunk stand.
            var ray = new CollisionRay(new Vector2(397f, 400f), new Vector2(1f, 0f), (int) (CollisionGroup.Opaque | CollisionGroup.LaserImpassable));
            var hits = physics.IntersectRay(map.MapId, ray, 6f).Select(h => h.HitEntity).ToList();
            Assert.That(hits, Does.Not.Contain(sunk), "a beam hit someone sunk.");

            bullet = entMan.Spawn("BulletDisabler", new MapCoordinates(new Vector2(397f, 400f), map.MapId));
            physics.SetLinearVelocity(bullet, new Vector2(20f, 0f));

            // A walled row of floor on the test grid.
            var grid = map.Grid;
            var plating = tiles["Plating"].TileId;
            for (var x = 0; x < 8; x++)
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), new Tile(plating));
            entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid.Owner, new Vector2(4.5f, 0.5f)));
            walker = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid.Owner, new Vector2(1.5f, 0.5f)));
            entMan.AddComponent<WGPsionicSunkComponent>(walker);
        });

        for (var i = 0; i < 60; i++)
        {
            await server.WaitPost(() => physics.SetLinearVelocity(walker, new Vector2(4f, 0f)));
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<StaminaComponent>(sunk).StaminaDamage, Is.Zero, "a bolt hit someone sunk.");
            Assert.That(transforms.GetWorldPosition(walker).X, Is.LessThan(4.1f), "someone sunk walked through a wall.");
            Assert.That(transforms.GetWorldPosition(walker).X, Is.GreaterThan(2f), "the walker never moved, so the wall proved nothing.");

            entMan.RemoveComponent<WGPsionicSunkComponent>(sunk);
            var ray = new CollisionRay(new Vector2(397f, 400f), new Vector2(1f, 0f), (int) (CollisionGroup.Opaque | CollisionGroup.LaserImpassable));
            var hits = physics.IntersectRay(map.MapId, ray, 6f).Select(h => h.HitEntity).ToList();
            Assert.That(hits, Does.Contain(sunk), "risen, they still can't be hit.");
            entMan.DeleteEntity(sunk);
            entMan.DeleteEntity(walker);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ABlastThrowsTheSunkUpStunned()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var undertow = server.System<WGPsionicUndertowSystem>();
        var near = EntityUid.Invalid;
        var far = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            near = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(400f, 400f), map.MapId));
            far = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(430f, 400f), map.MapId));
            entMan.AddComponent<WGPsionicSunkComponent>(near);
            entMan.AddComponent<WGPsionicSunkComponent>(far);
            var ev = new WGNoiseEvent(new MapCoordinates(new Vector2(408f, 400f), map.MapId), 25f, 1.5f, WGNoiseKind.Blast);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            Assert.That(undertow.IsSunk(near), Is.False, "a blast eight tiles off left them under.");
            Assert.That(entMan.HasComponent<StunnedComponent>(near), "the blast didn't stun them.");
            Assert.That(undertow.IsSunk(far), "a blast thirty tiles off pulled them up.");

            var shot = new WGNoiseEvent(new MapCoordinates(new Vector2(426f, 400f), map.MapId), 30f, 0.33f, WGNoiseKind.Gunfire);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref shot);
            Assert.That(undertow.IsSunk(far), Is.False, "a shot four tiles off left them under.");
            Assert.That(entMan.HasComponent<StunnedComponent>(far), Is.False, "a shot stunned them.");
            entMan.DeleteEntity(near);
            entMan.DeleteEntity(far);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ExileSendsToTheDeepAndBringsBackWhereTheyStood()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var deep = server.System<WGPsionicDeepSystem>();
        var transforms = server.System<SharedTransformSystem>();
        var atmos = server.System<AtmosphereSystem>();
        var mob = EntityUid.Invalid;
        var other = EntityUid.Invalid;
        var from = EntityCoordinates.Invalid;

        await server.WaitAssertion(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.3f, 0.6f)));
            other = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            from = entMan.GetComponent<TransformComponent>(mob).Coordinates;
            Assert.That(deep.Exile(mob, TimeSpan.FromSeconds(2)), "Exile failed.");
            Assert.That(deep.Exile(other, TimeSpan.FromSeconds(10)), "a second Exile failed.");
            Assert.That(deep.IsInDeep(mob));
            Assert.That(deep.Exile(mob, TimeSpan.FromSeconds(2)), Is.False, "someone was exiled twice.");
            var xform = entMan.GetComponent<TransformComponent>(mob);
            Assert.That(xform.MapUid, Is.EqualTo(deep.DeepMap), "Exile didn't move them to the Deep.");
            Assert.That(entMan.HasComponent<WGPsionicDeepMapComponent>(xform.MapUid), "the Deep's map isn't marked for clients.");
            Assert.That(xform.GridUid, Is.Not.EqualTo(entMan.GetComponent<TransformComponent>(other).GridUid), "two exiles share an island.");
            Assert.That((transforms.GetWorldPosition(mob) - transforms.GetWorldPosition(other)).Length(), Is.GreaterThan(100f));

            // The place itself: lit, named, and breathable from the first moment.
            var island = xform.GridUid!.Value;
            Assert.That(entMan.HasComponent<ImplicitRoofComponent>(island), Is.False, "the island has a roof, which keeps the Deep's light off its floor.");
            Assert.That(server.ProtoMan.HasIndex(WGPsionicDeepMapComponent.Biome), "the Deep's biome is missing.");
            Assert.That(entMan.TryGetComponent<SpaceBiomeSourceComponent>(island, out var source) && source.Id == WGPsionicDeepMapComponent.Biome,
                "the island doesn't name the Deep.");
            Assert.That(entMan.HasComponent<GridAtmosphereComponent>(island), Is.False, "the island holds air of its own, which the void round it would vent.");
            Assert.That(atmos.GetContainingMixture(mob)?.Pressure ?? 0f, Is.GreaterThan(90f), "a new arrival has no air.");
            Assert.That(atmos.GetContainingMixture(mob)?.GetMoles(Gas.Oxygen) ?? 0f, Is.GreaterThan(10f), "the Deep's air can't be breathed.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 3f));
        await server.WaitAssertion(() =>
        {
            Assert.That(deep.IsInDeep(mob), Is.False, "they were never brought back.");
            var xform = entMan.GetComponent<TransformComponent>(mob);
            Assert.That(xform.ParentUid, Is.EqualTo(from.EntityId), "they came back somewhere else.");
            Assert.That((xform.LocalPosition - from.Position).Length(), Is.LessThan(0.01f), "they came back somewhere else.");
            Assert.That(entMan.HasComponent<KnockedDownComponent>(mob), "they came back on their feet.");
            Assert.That(deep.IsInDeep(other), "the other came back early.");
            Assert.That(atmos.GetContainingMixture(other)?.Pressure ?? 0f, Is.GreaterThan(90f), "the Deep's air didn't last.");
            deep.Recall(other);
            Assert.That(entMan.GetComponent<TransformComponent>(other).MapID, Is.EqualTo(map.MapId), "Recall didn't bring them home.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(other);
        });

        await pair.CleanReturnAsync();
    }
}
