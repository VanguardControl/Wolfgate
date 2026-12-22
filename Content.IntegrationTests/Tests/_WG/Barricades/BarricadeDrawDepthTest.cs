#nullable enable
using Content.Client._WG.Barricades;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.IntegrationTests.Tests._WG.Barricades;

/// <summary>A folding barricade facing south covers mobs while it is up and lies under them while it is down (report 2634).</summary>
[TestFixture]
[TestOf(typeof(RotationDrawDepthSystem))]
public sealed class BarricadeDrawDepthTest
{
    [Test]
    public async Task FoldedBarricadeLiesUnderMobs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;
        var em = client.EntMan;

        await client.WaitAssertion(() =>
        {
            var barricade = em.SpawnEntity("CMBarricadeMetalDoor", MapCoordinates.Nullspace);
            client.System<SharedTransformSystem>().SetLocalRotation(barricade, Angle.Zero);
            var door = em.GetComponent<DoorComponent>(barricade);
            var sprite = em.GetComponent<SpriteComponent>(barricade);
            var depths = client.System<RotationDrawDepthSystem>();

            Assert.That(door.State, Is.EqualTo(DoorState.Closed));
            depths.FrameUpdate(0f);
            Assert.That(sprite.DrawDepth, Is.GreaterThan((int) DrawDepth.Mobs));

            Assert.That(client.System<SharedDoorSystem>().SetState(barricade, DoorState.Open, door));
            depths.FrameUpdate(0f);
            Assert.That(sprite.DrawDepth, Is.LessThan((int) DrawDepth.DeadMobs));

            em.DeleteEntity(barricade);
        });

        await pair.CleanReturnAsync();
    }
}