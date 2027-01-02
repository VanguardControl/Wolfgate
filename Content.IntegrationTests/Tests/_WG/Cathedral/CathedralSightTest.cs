#nullable enable
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Sight;
using Content.Server._WG.Lattice;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Lattice;
using Content.Shared.Buckle;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Interaction;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>Shut eyes on the Shard: what they cost, who has them, and the doors that only they find.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralSightSystem))]
public sealed class CathedralSightTest
{
    /// <summary>Everybody who comes can shut their eyes, and pays for it. The blind see as much then as anybody. The Choir don't pay, and where there is no song there is nothing to see.</summary>
    [Test]
    public async Task ShutEyes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        var sight = entMan.System<WGCathedralSightSystem>();
        var drift = entMan.System<WGDriftMindSystem>();
        var centre = entMan.GetComponent<WGCathedralLayerComponent>(ground).Centre;
        // Without a round the client isn't in the game, and there is no bar for the button.
        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
        var viewer = await PlanetFixture.AttachViewer(pair, ground, centre + new Vector2(0f, -66f));
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        var started = 0f;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent(viewer, out WGShutEyesComponent? eyes), Is.True);
            Assert.That(eyes!.Shut, Is.False);
            Assert.That(eyes.Action, Is.Not.Null);
            Assert.That(eyes.Known, Is.False);
            Assert.That(entMan.System<WGCathedralHintSystem>().Knows(viewer, WGCathedralHint.Eyes), Is.True, "Nothing tells them to shut their eyes.");
            Assert.That(sight.Of(viewer), Is.Zero);
            entMan.System<BlindableSystem>().AdjustEyeDamage(viewer, (int) BlurryVisionComponent.MaxMagnitude);
            Assert.That(entMan.HasComponent<BlurryVisionComponent>(viewer), Is.True);
        });

        // The first time by the button, as a player does it.
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var actions = client.System<Content.Client.Actions.ActionsSystem>();
            var (id, comp) = actions.GetClientActions().Single(one => client.EntMan.GetComponent<MetaDataComponent>(one.Id).EntityPrototype?.ID == "WGActionCathedralShutEyes");
            Assert.That(Glowing(), Is.EqualTo(new EntityUid?[] { id }), "Nothing points the button out.");
            actions.TriggerAction(id, comp);
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await client.WaitAssertion(() => Assert.That(Glowing(), Is.Empty, "The button goes on glowing."));
        await server.WaitAssertion(() =>
        {
            Assert.That(sight.IsShut(viewer), Is.True, "The button does nothing.");
            Assert.That(entMan.GetComponent<WGShutEyesComponent>(viewer).Known, Is.True, "It goes on glowing.");
            Assert.That(sight.Of(viewer), Is.EqualTo(1f));
            Assert.That(entMan.System<WGCathedralHintSystem>().Knows(viewer, WGCathedralHint.Shut), Is.True, "They shut their eyes and think nothing of it.");
            Assert.That(entMan.System<WGCathedralEyesSystem>().CanLook(viewer), Is.False, "What they see through shut eyes settles things.");
            started = entMan.GetComponentOrNull<WGDriftComponent>(viewer)?.Mind ?? 0f;

            // With no eyes left at all as well, but not from behind a blindfold.
            var blind = entMan.GetComponent<BlindableComponent>(viewer);
            Assert.That(entMan.HasComponent<BlurryVisionComponent>(viewer), Is.False, "To the blind it is a blur.");
            entMan.System<BlindableSystem>().AdjustEyeDamage(viewer, blind.MaxDamage);
            Assert.That(blind.IsBlind, Is.False, "To those who have no eyes it is dark.");
            entMan.AddComponent<TemporaryBlindnessComponent>(viewer);
            Assert.That(blind.IsBlind, Is.True, "Nothing blinds whoever has their eyes shut.");
            entMan.RemoveComponent<TemporaryBlindnessComponent>(viewer);
            Assert.That(blind.IsBlind, Is.False);
        });
        await PlanetFixture.RunWorldSeconds(pair, 10f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGDriftComponent>(viewer).Mind - started, Is.InRange(4f, 7.5f));
            drift.Add(viewer, 100f, WGDriftFlavour.Unmooring, 94.8f);

            // It has tricks of its own. None of the Coda's come here, however far gone somebody is.
            var profile = server.ProtoMan.Index<WGLatticeProfilePrototype>("WGDefault");
            Assert.That(entMan.System<WGDriftEffectsSystem>().Roll(pair.Player!, viewer, 90f, profile), Is.False);
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGDriftComponent>(viewer).Mind, Is.InRange(94f, WGCathedralSight.Most));

            // Open again, they still see it, as anyone would who is as far gone.
            Act(entMan, viewer);
            Assert.That(sight.IsShut(viewer), Is.False);
            Assert.That(sight.Of(viewer), Is.EqualTo(1f));
            Assert.That(entMan.GetComponent<BlindableComponent>(viewer).IsBlind, Is.True, "It has given them their eyes back.");
            Assert.That(entMan.HasComponent<BlurryVisionComponent>(viewer), Is.True);
            drift.Calm(viewer, 100f);
            Assert.That(sight.Of(viewer), Is.Zero);
            entMan.EnsureComponent<WGChoirMemberComponent>(viewer);
        });
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(sight.IsShut(viewer), Is.True, "The Choir don't see it as it is sung.");
            Assert.That(sight.Of(viewer), Is.EqualTo(1f));

            // With all six chapels gone it is only a place.
            entMan.GetComponent<WGCathedralLayerComponent>(ground).Lapsed = 0b111111;
            Assert.That(sight.Of(viewer), Is.Zero);
            entMan.System<SharedTransformSystem>().SetCoordinates(viewer, new EntityCoordinates(entMan.System<SharedMapSystem>().CreateMap(), Vector2.Zero));
        });
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGShutEyesComponent>(viewer), Is.False, "They take it with them.");
            Assert.That(entMan.GetComponent<BlindableComponent>(viewer).IsBlind, Is.True, "Whoever leaves with shut eyes sees without any.");
        });
        await pair.CleanReturnAsync();
        return;

        // What the buttons do that have the glow on them.
        EntityUid?[] Glowing()
        {
            var bar = client.ResolveDependency<IUserInterfaceManager>().ActiveScreen!.GetWidget<ActionsBar>()!;
            return bar.ActionsContainer.GetButtons().Where(button => button.Children.Any(child => child is Content.Client._WG.Cathedral.Sight.WGButtonGlow)).Select(button => button.ActionId).ToArray();
        }
    }

    /// <summary>There is a door at the back of a chapel for whoever sees one. To anybody else it is wall.</summary>
    [Test]
    public async Task ASungDoorIsAWall()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (_, ground) = await CathedralWorldTest.Build(pair, 7);
        var transform = entMan.System<SharedTransformSystem>();
        EntityUid door = default, chair = default;
        var way = Vector2.Zero;
        await server.WaitAssertion(() =>
        {
            var layer = entMan.GetComponent<WGCathedralLayerComponent>(ground);
            var doors = entMan.AllEntities<WGSungDoorComponent>().Select(one => (one.Owner, At: entMan.GetComponent<TransformComponent>(one))).Where(one => one.At.MapUid == ground).ToArray();
            Assert.That(doors, Is.Not.Empty, "The song has made no doors.");
            var land = entMan.GetComponent<Content.Server._WG.Cathedral.Land.WGCathedralLandComponent>(ground);
            var chapel = land.Plan!.Chapels[0];
            var found = doors.OrderBy(one => (one.At.LocalPosition - layer.Centre - chapel.Centre).Length()).First();
            door = found.Owner;
            // It is in the outer wall: the way in is toward the middle of the chapel.
            var off = layer.Centre + chapel.Centre - found.At.LocalPosition;
            way = System.MathF.Abs(off.X) > System.MathF.Abs(off.Y) ? new Vector2(System.MathF.Sign(off.X), 0f) : new Vector2(0f, System.MathF.Sign(off.Y));
        });
        var at = entMan.GetComponent<TransformComponent>(door).LocalPosition;
        var viewer = await PlanetFixture.AttachViewer(pair, ground, at - way);
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitPost(() => entMan.System<SharedInteractionSystem>().InteractHand(viewer, door));
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Beyond(), Is.LessThan(0f), "They go through a wall.");
            Act(entMan, viewer);
            entMan.System<SharedInteractionSystem>().InteractHand(viewer, door);
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Beyond(), Is.GreaterThan(0.5f), "They see a door and can't use it.");
            Assert.That(entMan.GetComponent<WGDriftComponent>(viewer).Mind, Is.GreaterThan(WGCathedralSight.DoorCosts));

            // And back again in a wheelchair, with a hand full.
            chair = entMan.SpawnAttachedTo("VehicleWheelchair", entMan.GetComponent<TransformComponent>(viewer).Coordinates);
            Assert.That(entMan.System<SharedBuckleSystem>().TryBuckle(viewer, viewer, chair), Is.True, "Test setup: they don't sit down.");
            Assert.That(entMan.System<SharedInteractionSystem>().InteractionActivate(viewer, door), Is.True, "It can't be used as other doors are.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Beyond(), Is.LessThan(-0.5f), "Nobody gets through in a wheelchair.");
            Assert.That(entMan.GetComponent<TransformComponent>(viewer).ParentUid, Is.EqualTo(chair), "Their chair is left behind.");
        });
        await pair.CleanReturnAsync();
        return;

        float Beyond() => Vector2.Dot(transform.GetWorldPosition(viewer) - at, way);
    }

    private static void Act(IEntityManager entMan, EntityUid viewer)
    {
        entMan.EventBus.RaiseLocalEvent(viewer, new WGCathedralShutEyesActionEvent { Performer = viewer });
    }
}
