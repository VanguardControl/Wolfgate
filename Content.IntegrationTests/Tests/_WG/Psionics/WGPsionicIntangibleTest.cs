#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Photography;
using Content.Client._WG.Psionics.Progression;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.LockOn;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Anomaly;
using Content.Server._WG.Psionics.Echo;
using Content.Server._WG.Psionics.Fold;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Pointing.EntitySystems;
using Content.Server.Shuttles.Systems;
using Content.Server.Singularity.EntitySystems;
using Content.Shared._WG.Photography;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Anomaly;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared._WG.Psionics.Fold;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Verbs;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using ClientInputSystem = Robust.Client.GameObjects.InputSystem;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>
/// What is only in the Undertow is on no other plane. Ships, singularities, gunners, items and an Esper's own powers all
/// leave it alone, nobody who can't see it is told of it, and what it is there for still works.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPsionicIntangibleSystem))]
public sealed class WGPsionicIntangibleTest
{
    private static readonly EntProtoId Shrine = WGPsionicShrineSystem.RelicShrine;
    private static readonly EntProtoId Angler = "MobWGPsionicAngler";
    private static readonly EntProtoId Mark = "WGPsionicLastWordsMark";
    private static readonly EntProtoId Charge = "C4";

    /// <summary>Everything that is put in the Undertow, and what it is known by.</summary>
    private static readonly Type[] Hidden =
    [
        typeof(WGPsionicShrineComponent), typeof(WGFieldAnomalyComponent), typeof(WGPsionicSeamComponent),
        typeof(WGPsionicLastWordsComponent), typeof(WGPsionicAnglerComponent),
    ];

    [Test]
    public async Task ShipsSingularitiesAndGunnersMissIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        var transform = server.System<SharedTransformSystem>();
        var lockOn = server.System<WGLockOnSystem>();
        var undertow = server.System<WGPsionicUndertowSystem>();
        var way = new Vector2(20f, 0f);
        var places = new Dictionary<EntityUid, Vector2>();
        EntityUid ship = default;
        EntityUid loose = default;

        await server.WaitAssertion(() =>
        {
            var grid = maps.CreateGridEntity(map.MapId);
            ship = grid.Owner;
            for (var x = 0; x < 10; x++)
            {
                for (var y = 0; y < 10; y++)
                {
                    maps.SetTile(grid, new Vector2i(x, y), map.Tile.Tile);
                }
            }

            transform.SetWorldPosition(ship, new Vector2(100f, 100f));
            Put(Shrine, new Vector2(125f, 105f));
            Put(Mark, new Vector2(127f, 105f));
            var anomalies = server.System<WGFieldAnomalySystem>();
            var anomaly = new Vector2(123f, 105f);
            places[anomalies.Summon(new MapCoordinates(anomaly, map.MapId))] = anomaly;
            anomalies.SendTo(map.MapId, anomaly);
            loose = Drop();
        });

        // Flown over them the way a pilot would, which is how one was first carried off.
        for (var i = 0; i < 60 && server.EntMan.GetComponent<TransformComponent>(ship).LocalPosition.X < 140f; i++)
        {
            await server.WaitPost(() =>
            {
                physics.SetBodyType(ship, BodyType.Dynamic);
                physics.SetLinearVelocity(ship, way);
            });
            await pair.RunTicksSync(4);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(ship).LocalPosition.X, Is.GreaterThanOrEqualTo(140f), "the ship never got there.");
            Assert.That(entMan.GetComponent<TransformComponent>(loose).GridUid, Is.EqualTo(ship), "the ship picks nothing up at all.");
            StillThere("a ship that went over it");
            physics.SetLinearVelocity(ship, Vector2.Zero);
            entMan.DeleteEntity(loose);

            // Arriving on top of them.
            loose = Drop();
            transform.SetWorldPosition(ship, new Vector2(120f, 100f));
            server.System<ShuttleSystem>().Smimsh(ship);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(loose), Is.False, "an arriving ship crushes nothing at all.");
            StillThere("a ship that arrived on it");

            transform.SetWorldPosition(ship, new Vector2(300f, 100f));
            loose = Drop();
            var hole = entMan.Spawn("Singularity", new MapCoordinates(new Vector2(125f, 105f), map.MapId));
            server.System<EventHorizonSystem>().ConsumeEntitiesInRange(hole, 5f);
            entMan.DeleteEntity(hole);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(loose), Is.False, "a singularity takes nothing at all.");
            StillThere("a singularity");

            var console = entMan.SpawnAttachedTo(null, new EntityCoordinates(ship, new Vector2(5f, 5f)));
            foreach (var (uid, place) in places)
            {
                Assert.That(lockOn.ResolveTarget(console, ship, new MapCoordinates(place, map.MapId)), Is.Null,
                    $"a gunner found {entMan.ToPrettyString(uid)} by clicking where it is.");
            }

            // Somebody sunk is there in the flesh, and mustn't be found either.
            var rock = new MapCoordinates(new Vector2(200f, 200f), map.MapId);
            var thing = entMan.Spawn(null, rock);
            Assert.That(lockOn.ResolveTarget(console, ship, rock), Is.EqualTo(thing), "a gunner can lock on to nothing at all.");
            undertow.SetInUndertow(thing, true);
            Assert.That(lockOn.ResolveTarget(console, ship, rock), Is.Null, "a gunner found what only an Esper can see.");
        });

        await pair.CleanReturnAsync();
        return;

        void Put(EntProtoId id, Vector2 place)
        {
            places[entMan.Spawn(id, new MapCoordinates(place, map.MapId))] = place;
        }

        // Something with no body that isn't in the Undertow, to show that whatever comes by does take things.
        EntityUid Drop()
        {
            return entMan.Spawn(null, new MapCoordinates(new Vector2(125f, 103f), map.MapId));
        }

        void StillThere(string after)
        {
            Assert.Multiple(() =>
            {
                foreach (var (uid, place) in places)
                {
                    Assert.That(entMan.EntityExists(uid) && !entMan.IsQueuedForDeletion(uid), $"{after} destroyed {entMan.ToPrettyString(uid)}.");
                    var xform = entMan.GetComponent<TransformComponent>(uid);
                    Assert.That(xform.ParentUid, Is.EqualTo(map.MapUid), $"{after} took {entMan.ToPrettyString(uid)} along.");
                    Assert.That((transform.GetWorldPosition(xform) - place).Length(), Is.LessThan(0.01f), $"{after} moved {entMan.ToPrettyString(uid)}.");
                }
            });
        }
    }

    [Test]
    public async Task NothingIsPutOnItOrDoneToIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var blocker = server.System<ActionBlockerSystem>();
        var fold = server.System<WGPsionicFoldSystem>();
        var hands = server.System<SharedHandsSystem>();
        var interaction = server.System<SharedInteractionSystem>();
        var psionics = server.System<WGPsionicsSystem>();
        var verbs = server.System<SharedVerbSystem>();
        EntityUid esper = default;
        EntityUid seam = default;

        await server.WaitAssertion(() =>
        {
            esper = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var psion = psionics.MakePsion(esper, 6, "WGPsionicFold")!.Value;
            var charge = entMan.SpawnAttachedTo(Charge, map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(esper, charge), "the charge wouldn't be picked up.");
            seam = fold.PressSeam(esper);
            var shrine = entMan.SpawnAttachedTo(Shrine, map.GridCoords);
            var angler = entMan.SpawnAttachedTo(Angler, map.GridCoords);

            foreach (var thing in new[] { shrine, seam, angler })
            {
                var name = entMan.ToPrettyString(thing);
                interaction.UserInteraction(esper, map.GridCoords, thing);
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.HasComponent<ActiveDoAfterComponent>(esper), Is.False, $"a charge can be planted on {name}.");
                    Assert.That(blocker.CanInteract(esper, thing), Is.False, $"{name} can be handled like anything else.");
                    Assert.That(blocker.CanAttack(esper, thing), Is.EqualTo(thing == angler), $"{name} and a blow.");
                    Assert.That(entMan.GetComponent<TransformComponent>(thing).ChildCount, Is.Zero, $"something hangs on {name}.");
                });
            }

            // The same charge thrown at the one that has a body.
            var ours = entMan.GetComponent<PhysicsComponent>(angler);
            var theirs = entMan.GetComponent<PhysicsComponent>(charge);
            var thrown = new PreventCollideEvent(angler, charge, ours, theirs,
                entMan.GetComponent<FixturesComponent>(angler).Fixtures.Values.First(),
                entMan.GetComponent<FixturesComponent>(charge).Fixtures.Values.First());
            entMan.EventBus.RaiseLocalEvent(angler, ref thrown);
            Assert.That(thrown.Cancelled, "a thrown charge lodges in an Angler, where only Espers see it.");

            // Their own powers: marked, a shrine could be swapped with, and so moved.
            psion.Comp.Powers.Clear();
            foreach (var power in server.ProtoMan.EnumeratePrototypes<WGPsionicPowerPrototype>())
            {
                psion.Comp.Powers.Add(power.ID);
                psion.Comp.Holds = 50;
                Assert.That(psionics.TryCast(psion, power.ID, shrine, null), Is.False, $"{power.ID} took hold of a shrine.");
            }

            Assert.That(fold.Marked(esper), Is.Null);
            entMan.DeleteEntity(angler);
            entMan.DeleteEntity(shrine);

            // What a Seam does itself still works, with the charge in hand and all.
            var close = Loc.GetString("wg-psionics-seam-close-verb");
            Assert.That(verbs.GetLocalVerbs(seam, esper, typeof(AlternativeVerb)).Any(verb => verb.Text == close), "a Seam can't be closed any more.");
            interaction.UserInteraction(esper, map.GridCoords, seam, altInteract: true);
            Assert.That(entMan.HasComponent<ActiveDoAfterComponent>(esper), "closing a Seam never started.");
        });

        for (var i = 0; i < 40 && entMan.EntityExists(seam); i++)
        {
            await pair.RunTicksSync(5);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(seam), Is.False, "a Seam never closed.");

            // The charge does plant, on something that is there.
            var crate = entMan.SpawnAttachedTo("CrateGenericSteel", map.GridCoords);
            interaction.UserInteraction(esper, map.GridCoords, crate);
            Assert.That(entMan.HasComponent<ActiveDoAfterComponent>(esper), "a charge can be planted on nothing at all.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AClickAsksForTheTrialAndNobodyElseIsTold()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var hands = server.System<SharedHandsSystem>();
        var chat = client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        EntityUid charge = default;
        EntityUid shrine = default;
        string name = default!;

        await server.WaitAssertion(() =>
        {
            shrine = entMan.SpawnAttachedTo(Shrine, player.Map.GridCoords);
            name = entMan.GetComponent<MetaDataComponent>(shrine).EntityName;
            charge = entMan.SpawnAttachedTo(Charge, player.Map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(player.Body, charge), "the charge wouldn't be picked up.");
            var psion = server.System<WGPsionicsSystem>().MakePsion(player.Body)!.Value;
            server.System<WGPsionicProgressionSystem>().Grant(psion, 100000f);
            Assert.That(server.System<WGPsionicUndertowSystem>().ToggleLook(player.Body));
        });

        await pair.RunTicksSync(30);
        await client.WaitAssertion(() =>
        {
            var seen = pair.ToClientUid(shrine);
            var use = client.ResolveDependency<IInputManager>().NetworkBindMap.KeyFunctionID(EngineKeyFunctions.Use);
            var click = new ClientFullInputCmdMessage(client.Timing.CurTick, client.Timing.TickFraction, use)
            {
                State = BoundKeyState.Down,
                Coordinates = client.EntMan.GetComponent<TransformComponent>(seen).Coordinates,
                Uid = seen,
            };
            Assert.That(client.System<ClientInputSystem>().HandleInputCommand(client.Session, EngineKeyFunctions.Use, click), "the click went on to the server as a use of the charge.");
        });

        await pair.RunTicksSync(15);
        await client.WaitAssertion(() =>
        {
            var windows = client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children;
            Assert.That(windows.OfType<WGPsionicRelicWindow>().Count(), Is.EqualTo(1), "a click with a charge in hand opened no trial.");

            // A camera has no Sense, whoever holds it.
            var seen = pair.ToClientUid(shrine);
            var sprite = client.EntMan.GetComponent<SpriteComponent>(seen);
            var xform = client.EntMan.GetComponent<TransformComponent>(seen);
            var filter = client.System<PhotoCaptureFilterSystem>();
            client.System<SpriteSystem>().SetVisible((seen, sprite), true);
            filter.Hide(new PhotoSquare(EntityUid.Invalid, client.System<SharedTransformSystem>().GetWorldPosition(xform), Angle.Zero, 3), xform.MapID, []);
            var shown = sprite.Visible;
            filter.Restore();
            Assert.That(shown, Is.False, "a shrine shows in a photograph.");
            Assert.That(sprite.Visible, "a photograph took a shrine away for good.");
            chat.History.Clear();
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ActiveDoAfterComponent>(player.Body), Is.False, "the click planted the charge.");
            Assert.That(hands.IsHolding(player.Body, charge), "the charge left their hand.");
            Assert.That(entMan.GetComponent<TransformComponent>(shrine).ChildCount, Is.Zero, "something hangs on the shrine.");
            Assert.That(server.System<PointingSystem>().TryPoint(player.Session, player.Map.GridCoords, shrine));
        });

        await pair.RunTicksSync(15);
        await client.WaitAssertion(() =>
        {
            var lines = chat.History.Select(entry => entry.Msg.Message).Where(line => line.StartsWith("You point at")).ToList();
            Assert.That(lines, Has.Count.EqualTo(1), "pointing at it says nothing.");
            Assert.That(lines[0], Does.Not.Contain(name), "whoever stands near reads the name of what they can't see.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A new thing for Espers' eyes only gets the marker as well, and no body unless it is a creature.</summary>
    [Test]
    public async Task EverythingInTheUndertowIsMarked()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var factory = server.EntMan.ComponentFactory;
            var found = 0;
            Assert.Multiple(() =>
            {
                foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    var layer = proto.TryComp<VisibilityComponent>(out var visibility, factory) ? visibility.Layer : 0;
                    if (proto.Abstract || layer != WGPsionics.UndertowLayer && !Hidden.Any(type => proto.HasComp(type, factory)))
                        continue;

                    found++;
                    if (!proto.TryComp<WGPsionicIntangibleComponent>(out var intangible, factory))
                        Assert.Fail($"{proto.ID} is only for Espers to see, but it isn't marked WGPsionicIntangible.");
                    else if (!intangible.Creature)
                        Assert.That(proto.HasComp<PhysicsComponent>(factory) || proto.HasComp<FixturesComponent>(factory), Is.False, $"{proto.ID} has a body.");
                }
            });
            Assert.That(found, Is.GreaterThanOrEqualTo(Hidden.Length));
        });
        await pair.CleanReturnAsync();
    }
}
