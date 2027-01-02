#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.Cleanup;
using Content.Server._WG.Encounters.Components;
using Content.Server.Storage.EntitySystems;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Cleanup;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.CCVar;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cleanup;

/// <summary>The body of an NPC nobody came back for becomes remains that hold its gear; one anybody has a use for stays.</summary>
[TestFixture]
[TestOf(typeof(WGBodyCleanupSystem))]
public sealed class BodyCleanupTest
{
    private const string Person = "WGBodyCleanupTestPerson";
    private const string Beast = "WGBodyCleanupTestAnimal";

    /// <summary>Seconds a body has to lie there in these tests.</summary>
    private const float Wait = 1f;

    /// <summary>Ticks between making a mob and killing it, so that it doesn't count as put there dead.</summary>
    private const int Lifetime = 40;

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGBodyCleanupTestPerson
  parent: MobHuman
  components:
  - type: HTN
    rootTask:
      task: IdleCompound

- type: entity
  id: WGBodyCleanupTestAnimal
  parent: MobReindeerDoe
  components:
  - type: HTN
    rootTask:
      task: IdleCompound
";

    /// <summary>
    /// A person's body becomes remains with all it wore inside, one without looks of its own too, and one that died in its
    /// chair and slid off. An animal's becomes bones, and what was stuck in a body falls off. Searching the remains drops
    /// everything. A dry run does none of it.
    /// </summary>
    [Test]
    public async Task OldBodiesBecomeRemainsWithTheirGearInside()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var bodies = server.System<WGBodyCleanupSystem>();
        var map = await pair.CreateTestMap();
        var floor = map.Grid.Owner;
        EntityUid dressed = default, bare = default, animal = default, mercenary = default, seated = default, chair = default;
        EntityUid clothes = default, pen = default, bag = default, bagged = default, spear = default;
        var all = Array.Empty<EntityUid>();

        await SetUp(pair, floor);
        await server.WaitAssertion(() =>
        {
            dressed = entMan.SpawnAttachedTo(Person, At(floor, 2));
            bare = entMan.SpawnAttachedTo(Person, At(floor, 8));
            animal = entMan.SpawnAttachedTo(Beast, At(floor, 14));
            mercenary = entMan.SpawnAttachedTo("MobMercenarySoldierPistol", At(floor, 20));
            seated = entMan.SpawnAttachedTo(Person, At(floor, 26));
            chair = entMan.SpawnAttachedTo("Chair", At(floor, 26));
            all = new[] { dressed, bare, animal, mercenary, seated };

            clothes = Wear("ClothingUniformJumpsuitColorGrey", "jumpsuit");
            pen = Wear("Pen", "pocket1");
            bag = Wear("ClothingBackpack", "back");
            bagged = entMan.SpawnAttachedTo("CrowbarRed", At(floor, 2));
            Assert.That(server.System<SharedStorageSystem>().Insert(bag, bagged, out _, playSound: false), Is.True);
        });

        await server.WaitRunTicks(Lifetime);
        await server.WaitAssertion(() =>
        {
            spear = entMan.SpawnAttachedTo("Spear", At(floor, 2));
            entMan.EventBus.RaiseLocalEvent(spear, new ThrowDoHitEvent(spear, dressed, new ThrownItemComponent()));
            Assert.That(entMan.GetComponent<TransformComponent>(spear).ParentUid, Is.EqualTo(dressed), "Precondition: the spear is stuck in the body.");

            var buckle = server.System<SharedBuckleSystem>();
            Assert.That(buckle.TryBuckle(seated, seated, chair, popup: false), Is.True, "Precondition: it sits down.");
            Kill(pair, all);
            Assert.That(entMan.GetComponent<TransformComponent>(seated).ParentUid, Is.EqualTo(chair), "Precondition: it died in its chair.");
            buckle.Unbuckle(seated, seated);
        });

        var taken = bodies.Taken;
        await Pass(pair, Wait + 0.5f);
        await server.WaitAssertion(() =>
        {
            foreach (var body in all)
            {
                Assert.That(entMan.Deleted(body), Is.False, "A dry run took a body.");
                Assert.That(entMan.GetComponent<WGNpcBodyComponent>(body).Counted, Is.True,
                    $"The dry run didn't count a body: {entMan.GetComponent<WGNpcBodyComponent>(body).Kept}.");
            }

            Assert.That(bodies.Taken, Is.EqualTo(taken));
            server.CfgMan.SetCVar(WGFloorCleanupCVars.BodyDryRun, false);
        });

        await Pass(pair, 0f);
        EntityUid remains = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(all.Where(body => !entMan.Deleted(body)), Is.Empty, "An old body is still there.");
            Assert.That(bodies.Taken, Is.EqualTo(taken + all.Length));

            remains = Only("WGRemains", 2);
            Only("SojournHumanRemains", 8);
            Only("WGAnimalBones", 14);

            // It comes with its gear.
            Only("WGRemains", 20);
            Only("SojournHumanRemains", 26);

            var inside = server.System<SharedContainerSystem>().GetContainer(remains, WGRemainsComponent.GearContainer);
            Assert.That(inside.ContainedEntities, Is.EquivalentTo(new[] { clothes, pen, bag }), "The remains don't hold what the body wore.");
            Assert.That(entMan.GetComponent<TransformComponent>(bagged).ParentUid, Is.EqualTo(bag), "The bag lost what was in it.");
            Assert.That(entMan.GetComponent<TransformComponent>(spear).ParentUid, Is.EqualTo(floor), "What was stuck in the body didn't fall off.");

            var searcher = entMan.SpawnAttachedTo("MobHuman", At(floor, 3));
            server.System<WGRemainsSystem>().Search((remains, entMan.GetComponent<WGRemainsComponent>(remains)), searcher);
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(remains), Is.True);
            foreach (var item in new[] { clothes, pen, bag })
            {
                Assert.That(entMan.GetComponent<TransformComponent>(item).ParentUid, Is.EqualTo(floor), "Searching the remains didn't drop what was in them.");
            }

            // An item now, which litter cleanup can take away.
            Assert.That(entMan.HasComponent<ItemComponent>(Only("SojournHumanRemains", 2)), Is.True);
        });

        await pair.CleanReturnAsync();
        return;

        EntityUid Wear(string proto, string slot)
        {
            var item = entMan.SpawnAttachedTo(proto, At(floor, 2));
            Assert.That(server.System<InventorySystem>().TryEquip(dressed, item, slot, silent: true, force: true), Is.True, $"Precondition: it wears {proto}.");
            return item;
        }

        // The one thing of a prototype that lies about where a body lay.
        EntityUid Only(string proto, int x)
        {
            var found = new List<EntityUid>();
            var query = entMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID == proto && xform.ParentUid == floor && Math.Abs(xform.LocalPosition.X - x - 0.5f) < 2f)
                    found.Add(uid);
            }

            Assert.That(found, Has.Count.EqualTo(1), $"There is no {proto} where the body lay, or several.");
            return found[0];
        }
    }

    /// <summary>
    /// A body a player was in, dragged or stored, even if it only died then, one that is wanted, holds something of somebody's
    /// or has somebody near, and one at a protected site all stay. So does one that got up again or was put there dead.
    /// </summary>
    [Test]
    public async Task BodiesSomebodyHasAUseForStay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var minds = server.System<SharedMindSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();
        var floor = map.Grid.Owner;
        var bodies = new Dictionary<string, EntityUid>();
        EntityUid site = default, mind = default;

        await SetUp(pair, floor, dryRun: false);
        await server.WaitPost(() =>
        {
            site = server.System<SharedMapSystem>().CreateGridEntity(map.MapId).Owner;
            xforms.SetLocalPosition(site, new Vector2(0f, 200f));
            entMan.AddComponent<CleanupImmuneComponent>(site);
        });
        await PlanetFixture.LayTiles(pair, site, Vector2i.Zero, new Vector2i(4, 4));
        await server.WaitPost(() =>
        {
            foreach (var name in new[]
                     {
                         "alone", "played", "dragged", "stored", "revived", "wanted", "laden", "augmented", "died dragged", "died stored",
                         "with a knife sewn in",
                     })
            {
                bodies[name] = entMan.SpawnAttachedTo(Person, At(floor, bodies.Count * 4));
            }

            // Out of reach of the others, as a body with a mind counts as somebody near.
            bodies["asleep"] = entMan.SpawnAttachedTo(Person, At(floor, 76));
            bodies["attended"] = entMan.SpawnAttachedTo(Person, At(floor, 96));
            bodies["sheltered"] = entMan.SpawnAttachedTo(Person, At(site, 2));

            // One a player has been in, and one whose player lost their connection.
            server.PlayerMan.SetAttachedEntity(pair.Player!, bodies["played"]);
            mind = minds.CreateMind(null).Owner;
            minds.TransferTo(mind, bodies["asleep"]);
        });
        await pair.RunTicksSync(Lifetime);

        // Drags a body, and then goes to stand by another.
        var player = await PlanetFixture.AttachViewer(pair, floor, At(floor, 9).Position);
        await server.WaitAssertion(() =>
        {
            bodies["put there dead"] = entMan.SpawnAttachedTo(Person, At(floor, 60));
            var pulling = server.System<PullingSystem>();
            var storage = server.System<EntityStorageSystem>();
            Drag("died dragged");
            var stored = Store("died stored");
            Kill(pair, bodies.Values.ToArray());

            LetGo("died dragged");
            Open("died stored", stored);
            Drag("dragged");
            LetGo("dragged");
            Open("stored", Store("stored"));
            xforms.SetCoordinates(player, At(floor, 100));

            var parts = server.System<SharedBodySystem>();
            var torso = parts.GetBodyChildrenOfType(bodies["with a knife sewn in"], BodyPartType.Torso).First();
            var knife = entMan.SpawnAttachedTo("CombatKnife", At(floor, 50));
            Assert.That(server.System<ItemSlotsSystem>().TryInsert(torso.Id, torso.Component.ItemInsertionSlot, knife, null), Is.True,
                "Precondition: the knife went in.");

            server.System<MobStateSystem>().ChangeMobState(bodies["revived"], MobState.Alive);
            entMan.AddComponent<WGEncounterBountyTargetComponent>(bodies["wanted"]);
            entMan.SpawnAttachedTo("SheetSteel1", new EntityCoordinates(bodies["laden"], Vector2.Zero));
            entMan.AddComponent<CyberneticsComponent>(parts.GetBodyChildren(bodies["augmented"]).Last().Id);
            return;

            void Drag(string name)
            {
                Assert.That(pulling.TryStartPull(player, bodies[name]), Is.True, $"Precondition: the pull did not start: {name}.");
            }

            void LetGo(string name)
            {
                Assert.That(pulling.TryStopPull(bodies[name], entMan.GetComponent<PullableComponent>(bodies[name])), Is.True);
            }

            EntityUid Store(string name)
            {
                var bag = entMan.SpawnAttachedTo("BodyBag", entMan.GetComponent<TransformComponent>(bodies[name]).Coordinates);
                Assert.That(storage.Insert(bodies[name], bag), Is.True, $"Precondition: it didn't go into the bag: {name}.");
                return bag;
            }

            void Open(string name, EntityUid bag)
            {
                storage.OpenStorage(bag);
                Assert.That(entMan.GetComponent<TransformComponent>(bodies[name]).ParentUid, Is.EqualTo(floor), $"Precondition: it is out of the bag again: {name}.");
            }
        });

        await Pass(pair, Wait + 0.5f);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var (name, body) in bodies)
                {
                    Assert.That(entMan.Deleted(body), Is.EqualTo(name == "alone"), $"The body: {name}.");
                }

                // No longer watched, or never were.
                foreach (var name in new[] { "played", "asleep", "dragged", "stored", "died dragged", "died stored", "revived", "put there dead" })
                {
                    Assert.That(entMan.HasComponent<WGNpcBodyComponent>(bodies[name]), Is.False, $"Still watched: {name}.");
                }

                // Each of the rest has a reason of its own.
                var reasons = new[] { "attended", "sheltered", "wanted", "laden", "augmented" }
                    .Select(name => entMan.GetComponentOrNull<WGNpcBodyComponent>(bodies[name])?.Kept)
                    .ToList();
                Assert.That(reasons, Has.None.Null);
                Assert.That(reasons, Is.Unique);
                Assert.That(entMan.GetComponentOrNull<WGNpcBodyComponent>(bodies["with a knife sewn in"])?.Kept,
                    Is.EqualTo(entMan.GetComponentOrNull<WGNpcBodyComponent>(bodies["laden"])?.Kept));
            });

            minds.TransferTo(mind, null, createGhost: false);
            entMan.DeleteEntity(mind);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The middle of a floor's tile in the second row.</summary>
    private static EntityCoordinates At(EntityUid floor, int x)
    {
        return new EntityCoordinates(floor, new Vector2(x + 0.5f, 1.5f));
    }

    /// <summary>Lays a long floor, and has bodies go after a second.</summary>
    private static async Task SetUp(TestPair pair, EntityUid floor, bool dryRun = true)
    {
        await PlanetFixture.LayTiles(pair, floor, Vector2i.Zero, new Vector2i(103, 3));
        await pair.Server.WaitPost(() =>
        {
            var cfg = pair.Server.CfgMan;
            cfg.SetCVar(CCVars.NPCEnabled, false);
            cfg.SetCVar(WGFloorCleanupCVars.BodyMinutes, Wait / 60f);
            cfg.SetCVar(WGFloorCleanupCVars.BodyDryRun, dryRun);
        });
    }

    /// <summary>Kills mobs; call on the server thread.</summary>
    private static void Kill(TestPair pair, params EntityUid[] bodies)
    {
        var states = pair.Server.System<MobStateSystem>();
        foreach (var body in bodies)
        {
            states.ChangeMobState(body, MobState.Dead);
            Assert.That(states.IsDead(body), Is.True, "Precondition: it is dead.");
        }
    }

    /// <summary>Waits, and has every body judged that is due by then.</summary>
    private static async Task Pass(TestPair pair, float wait)
    {
        await Run(pair, pair.SecondsToTicks(wait));
        await pair.Server.WaitPost(pair.Server.System<WGBodyCleanupSystem>().PassNow);

        // One is judged a tick, and half a second passes between two that are taken.
        await Run(pair, 90);
    }

    private static Task Run(TestPair pair, int ticks)
    {
        return pair.Settings.Connected ? pair.RunTicksSync(ticks) : pair.Server.WaitRunTicks(ticks);
    }
}
