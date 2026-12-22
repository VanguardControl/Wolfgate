using System.Collections.Generic;
using System.Linq;
using Content.Client.Popups;
using Content.Server._WG.Proteans;
using Content.Server.Hands.Systems;
using Content.Server.Polymorph.Components;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DeviceLinking;
using Content.Shared.Doors.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Content.Shared.Polymorph;
using Content.Shared.Polymorph.Components;
using Content.Shared.Polymorph.Systems;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stunnable;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>The puddle and what it leaves behind, seeping under doors, and the animals.</summary>
[TestFixture]
[TestOf(typeof(WGProteanFormsSystem))]
public sealed class ProteanFormsTest
{
    private const string Protean = "MobWGProtean";

    /// <summary>A puddle drops what it can't carry, costs a sixteenth of the upkeep and gathers back.</summary>
    [Test]
    public async Task PuddleTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var forms = entities.System<WGProteanFormsSystem>();
        var nanomass = entities.System<WGNanomassSystem>();
        EntityUid mob = default, puddle = default, rifle = default, pen = default, held = default;
        var start = 0f;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            entities.System<SharedGodmodeSystem>().EnableGodmode(mob);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value.Owner;
            var storage = entities.System<SharedStorageSystem>();
            rifle = entities.SpawnAttachedTo("WeaponRifleAk", map.GridCoords);
            pen = entities.SpawnAttachedTo("Pen", map.GridCoords);
            held = entities.SpawnAttachedTo("Wrench", map.GridCoords);
            Assert.That(storage.Insert(harness, rifle, out _, playSound: false), "the harness should take a rifle");
            Assert.That(storage.Insert(harness, pen, out _, playSound: false));
            Assert.That(entities.System<SharedHandsSystem>().TryPickupAnyHand(mob, held));

            nanomass.SetMass(mob, 100f);
            puddle = forms.TryPuddle((mob, entities.GetComponent<WGProteanFormsComponent>(mob))) ?? default;
            Assert.That(puddle, Is.Not.EqualTo(default(EntityUid)), "it should become a puddle");

            var containers = entities.System<SharedContainerSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(containers.TryGetContainingContainer(rifle, out var holder) && holder.Owner == harness, Is.False, "the rifle should stay behind");
                Assert.That(containers.TryGetContainingContainer(pen, out var penHolder) && penHolder.Owner == harness, "small things travel inside");
                Assert.That(containers.IsEntityInContainer(held), Is.False, "the hands should be empty");
                Assert.That(entities.HasComponent<Content.Shared._WG.RMCCore.Vents.VentCrawlerComponent>(puddle), "a puddle can crawl vents");
                Assert.That(entities.GetComponent<MetaDataComponent>(mob).EntityPaused, "the body waits paused");
            });
            start = nanomass.GetMass(mob);
        });

        await pair.RunSeconds(60f);

        await server.WaitAssertion(() =>
        {
            var upkeep = entities.GetComponent<WGNanomassComponent>(mob).Upkeep;
            var rate = (start - nanomass.GetMass(mob)) / 60f;
            Assert.That(rate, Is.InRange(upkeep / 20f, upkeep / 12f), $"a puddle should cost about a sixteenth of the upkeep, not {rate}");

            var body = forms.Gather((puddle, entities.GetComponent<WGProteanFormComponent>(puddle)));
            Assert.That(body, Is.EqualTo(mob), "gathering should bring back the same body");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The button that made a shape is on the shape, lit, and changes it back.</summary>
    [Test]
    public async Task SameButtonTest([Values] bool animal)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var actions = entities.System<SharedActionsSystem>();
        EntityUid mob = default;

        await server.WaitPost(() => mob = entities.SpawnAttachedTo(Protean, map.GridCoords));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            entities.System<WGNanomassSystem>().SetMass(mob, 100f);
            if (animal)
                Assert.That(entities.System<WGProteanFormsSystem>().TrySelectAnimal(mob, "MobMouse"));
            else
                entities.EventBus.RaiseLocalEvent(mob, new WGProteanPuddleActionEvent { Performer = mob });

            var shape = entities.AllEntities<WGProteanFormComponent>().Single(f => f.Comp.Body == mob).Owner;
            var (id, action) = actions.GetActions(shape).Single(a =>
                entities.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID == (animal ? "ActionWGProteanMimicAnimal" : "ActionWGProteanPuddle"));
            Assert.That(action.Toggled, "it should be lit");
            actions.PerformAction(shape, null, id, action, action.BaseEvent, server.Timing.CurTime, false);
            Assert.That(entities.GetComponent<MetaDataComponent>(mob).EntityPaused, Is.False, "pressing it again should bring the body back");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A shape takes eight cells of small things from all a Protean carries, the smallest first; the rest and anything larger drops.</summary>
    [Test]
    public async Task ShapeCarriesLittleTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var containers = entities.System<SharedContainerSystem>();
        EntityUid mob = default;

        await server.WaitPost(() => mob = entities.SpawnAttachedTo(Protean, map.GridCoords));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value.Owner;
            var storage = entities.System<SharedStorageSystem>();
            var inventory = entities.System<InventorySystem>();
            var pens = new List<EntityUid>();
            for (var i = 0; i < 10; i++)
            {
                var pen = entities.SpawnAttachedTo("Pen", map.GridCoords);
                Assert.That(storage.Insert(harness, pen, out _, playSound: false));
                pens.Add(pen);
            }

            var tool = entities.SpawnAttachedTo("Multitool", map.GridCoords);
            Assert.That(inventory.TryEquip(mob, tool, "pocket1", silent: true, force: true));
            var belt = entities.SpawnAttachedTo("ClothingBeltUtility", map.GridCoords);
            Assert.That(inventory.TryEquip(mob, belt, "belt", silent: true, force: true));

            entities.System<WGNanomassSystem>().SetMass(mob, 100f);
            Assert.That(entities.System<WGProteanFormsSystem>().TryPuddle((mob, entities.GetComponent<WGProteanFormsComponent>(mob))), Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(pens.Count(p => containers.IsEntityInContainer(p)), Is.EqualTo(8), "a pen fills one cell");
                Assert.That(containers.IsEntityInContainer(tool), Is.False, "what is in a pocket counts too, after smaller things");
                Assert.That(containers.IsEntityInContainer(belt), Is.False, "a belt is no small thing");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A door the Protean has no access to takes 12 seconds, any other 5, and one made to hold people refuses it.</summary>
    [Test]
    public async Task SeepAccessTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var forms = entities.System<WGProteanFormsSystem>();
        var maps = entities.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid;
            for (var x = 0; x < 3; x++)
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            var mob = entities.SpawnAttachedTo(Protean, maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(0, 0)));
            var puddle = forms.TryPuddle((mob, entities.GetComponent<WGProteanFormsComponent>(mob)))!.Value;
            var form = new Entity<WGProteanFormComponent>(puddle, entities.GetComponent<WGProteanFormComponent>(puddle));

            EntityUid Door(string proto) => entities.SpawnAttachedTo(proto, maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(1, 0)));

            var open = Door("Airlock");
            Assert.That(forms.SeepTime(form, open), Is.EqualTo(TimeSpan.FromSeconds(5)));
            entities.DeleteEntity(open);

            var locked = Door("AirlockCommandLocked");
            Assert.That(forms.SeepTime(form, locked), Is.EqualTo(TimeSpan.FromSeconds(12)));
            Assert.That(forms.SeepRefusal(form, locked, out _), Is.Null);
            entities.DeleteEntity(locked);

            foreach (var proto in new[] { "AirlockBrigLocked", "AirlockNfsdBrigGlassLocked", "WindoorSecureBrigLocked" })
            {
                var brig = Door(proto);
                Assert.That(forms.FinishSeep(form, brig), Is.False, $"{proto} should refuse");
                entities.DeleteEntity(brig);
            }

            // A plain door a cell timer opens is a cell door.
            var timed = Door("Airlock");
            var timer = entities.SpawnAttachedTo("BrigTimer", map.GridCoords);
            Assert.That(forms.SeepRefusal(form, timed, out _), Is.Null);
            entities.System<SharedDeviceLinkSystem>().LinkDefaults(null, timer, timed);
            Assert.That(forms.SeepRefusal(form, timed, out _), Is.Not.Null, "a cell door should refuse it");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A puddle comes out on the far side of a closed door, which stays closed; a welded one stops it.</summary>
    [Test]
    public async Task SeepTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var forms = entities.System<WGProteanFormsSystem>();
        var maps = entities.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid;
            for (var x = 0; x < 3; x++)
            {
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            }

            var mob = entities.SpawnAttachedTo(Protean, maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(0, 0)));
            entities.System<SharedGodmodeSystem>().EnableGodmode(mob);
            var door = entities.SpawnAttachedTo("Airlock", maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(1, 0)));
            var puddle = forms.TryPuddle((mob, entities.GetComponent<WGProteanFormsComponent>(mob)))!.Value;
            var form = new Entity<WGProteanFormComponent>(puddle, entities.GetComponent<WGProteanFormComponent>(puddle));

            entities.System<WeldableSystem>().SetWeldedState(door, true);
            Assert.That(forms.FinishSeep(form, door), Is.False, "a welded door should stop it");

            entities.System<WeldableSystem>().SetWeldedState(door, false);
            Assert.That(forms.FinishSeep(form, door), "it should get under a closed door");
            var tile = maps.TileIndicesFor(grid.Owner, grid.Comp, entities.GetComponent<TransformComponent>(puddle).Coordinates);
            Assert.Multiple(() =>
            {
                Assert.That(tile, Is.EqualTo(new Vector2i(2, 0)), "it should come out one tile past the door");
                Assert.That(entities.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Closed), "the door never opens");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Breaking a copy takes only the copy's own actions; the Protean keeps every action it gave itself.</summary>
    [Test]
    public async Task MimicKeepsActionsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var forms = entities.System<WGProteanFormsSystem>();
        var nanomass = entities.System<WGNanomassSystem>();
        var actions = entities.System<SharedActionsSystem>();
        EntityUid mob = default;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            entities.System<SharedGodmodeSystem>().EnableGodmode(mob);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var comp = entities.GetComponent<WGProteanFormsComponent>(mob);
            var target = entities.SpawnAttachedTo("Wrench", map.GridCoords);
            nanomass.SetMass(mob, 100f);

            Assert.That(forms.TryMimic((mob, comp), target), "it should copy a wrench");
            Assert.That(entities.HasComponent<ChameleonDisguisedComponent>(mob), "it should be disguised");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(100f - comp.ChangeCost).Within(0.01f), "a copy costs the change cost");
            Assert.That(entities.System<SharedChameleonProjectorSystem>().TryReveal(mob), "the copy should break");

            var held = actions.GetActions(mob).Select(a => a.Id).ToHashSet();
            Assert.Multiple(() =>
            {
                Assert.That(comp.ActionEntities, Has.Count.EqualTo(comp.Actions.Count));
                foreach (var action in comp.ActionEntities)
                {
                    Assert.That(held, Does.Contain(action), $"{entities.ToPrettyString(action)} should stay on the Protean");
                }

                Assert.That(entities.HasComponent<ChameleonProjectorComponent>(mob), Is.False, "the Protean is not its own projector");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A shape that is deleted brings the body back where it was, unpaused, with the mind, and collapses it.</summary>
    [Test]
    public async Task DeletedShapeReturnsBodyTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var forms = entities.System<WGProteanFormsSystem>();
        var minds = entities.System<SharedMindSystem>();
        EntityUid mob = default, mouse = default, mindId = default;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            var mind = minds.CreateMind(null, "Protean");
            mindId = mind.Owner;
            minds.TransferTo(mindId, mob, mind: mind.Comp);
            entities.System<WGNanomassSystem>().SetMass(mob, 100f);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(forms.TrySelectAnimal(mob, "MobMouse"), "the mouse should be one of the animals");
            mouse = entities.GetComponent<MindComponent>(mindId).OwnedEntity ?? default;
            Assert.That(entities.HasComponent<WGProteanFormComponent>(mouse), "the mind should be in the mouse");
            Assert.That(entities.GetComponent<MetaDataComponent>(mob).EntityPaused, "the body waits paused");
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() => entities.DeleteEntity(mouse));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<TransformComponent>(mob).MapUid, Is.EqualTo(map.MapUid), "the body should be back on the map");
                Assert.That(entities.GetComponent<MetaDataComponent>(mob).EntityPaused, Is.False, "the body should not be paused");
                Assert.That(entities.GetComponent<MindComponent>(mindId).OwnedEntity, Is.EqualTo(mob), "the mind should be back in the body");
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(mob), "losing the shape should collapse it");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A copy refused from inside a locker costs nothing and drops nothing.</summary>
    [Test]
    public async Task RefusedChangeIsFreeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var forms = entities.System<WGProteanFormsSystem>();
        var nanomass = entities.System<WGNanomassSystem>();
        EntityUid mob = default;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            entities.System<SharedGodmodeSystem>().EnableGodmode(mob);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var hands = entities.System<SharedHandsSystem>();
            var held = entities.SpawnAttachedTo("Wrench", map.GridCoords);
            var target = entities.SpawnAttachedTo("Screwdriver", map.GridCoords);
            var locker = entities.SpawnAttachedTo("ClosetEmergency", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(mob, held));
            Assert.That(entities.System<SharedEntityStorageSystem>().Insert(mob, locker), "the Protean should fit in the locker");
            nanomass.SetMass(mob, 100f);

            Assert.That(forms.TryMimic((mob, entities.GetComponent<WGProteanFormsComponent>(mob)), target), Is.False, "it can't copy from inside a locker");
            Assert.Multiple(() =>
            {
                Assert.That(nanomass.GetMass(mob), Is.EqualTo(100f).Within(0.01f), "a refused copy costs nothing");
                Assert.That(hands.IsHolding(mob, held), "a refused copy drops nothing");
                Assert.That(entities.HasComponent<ChameleonDisguisedComponent>(mob), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A shape is as hurt as the body it came from, changing back and forth heals nothing, and a shape at its own
    /// limit takes the body to its.
    /// </summary>
    [Test]
    [TestCase("")]
    [TestCase("MobMouse")]
    [TestCase("MobButterfly")]
    [TestCase("MobRaccoon")]
    public async Task DamageCarriesTest(string animal)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var forms = entities.System<WGProteanFormsSystem>();
        var damage = entities.System<DamageableSystem>();
        var thresholds = entities.System<MobThresholdSystem>();
        var blunt = server.ProtoMan.Index<DamageTypePrototype>("Blunt");
        EntityUid mob = default;

        EntityUid Become()
        {
            entities.System<WGNanomassSystem>().SetMass(mob, 100f);
            if (animal == "")
                return forms.TryPuddle((mob, entities.GetComponent<WGProteanFormsComponent>(mob)))!.Value;

            Assert.That(forms.TrySelectAnimal(mob, animal));
            var query = entities.EntityQueryEnumerator<WGProteanFormComponent>();
            while (query.MoveNext(out var uid, out var form))
            {
                if (form.Body == mob && !entities.IsQueuedForDeletion(uid))
                    return uid;
            }

            Assert.Fail("there should be a shape");
            return default;
        }

        void Gather(EntityUid shape) => Assert.That(forms.Gather((shape, entities.GetComponent<WGProteanFormComponent>(shape))), Is.EqualTo(mob));
        float Hurt(EntityUid uid) => entities.GetComponent<DamageableComponent>(uid).TotalDamage.Float();

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            // The test map has no air, and only the test's own damage should count.
            entities.EnsureComponent<Content.Server.Atmos.Components.PressureImmunityComponent>(mob);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(thresholds.TryGetIncapThreshold(mob, out var bodyLimit));
            damage.TryChangeDamage(mob, new DamageSpecifier(blunt, 10f), ignoreResistances: true);
            for (var i = 0; i < 5; i++)
            {
                var there = Become();
                Assert.That(thresholds.TryGetIncapThreshold(there, out var limit));
                Assert.That(Hurt(there) / limit!.Value.Float(), Is.EqualTo(10f / bodyLimit!.Value.Float()).Within(0.01f), "the shape should be as hurt as the body");
                Gather(there);
                Assert.That(Hurt(mob), Is.EqualTo(10f).Within(0.001f), "changing back and forth should change nothing");
            }

            // A small hit stays a small hit.
            var shape = Become();
            Assert.That(thresholds.TryGetIncapThreshold(shape, out var shapeLimit));
            damage.TryChangeDamage(shape, new DamageSpecifier(blunt, shapeLimit!.Value * 0.2f), ignoreResistances: true);
            Gather(shape);
            Assert.That(Hurt(mob), Is.EqualTo(25f).Within(0.2f), "a fifth of the shape's health is a fifth of the body's");

            // Exactly what is left of the shape is exactly what is left of the body.
            shape = Become();
            var left = shapeLimit.Value - entities.GetComponent<DamageableComponent>(shape).TotalDamage;
            damage.TryChangeDamage(shape, new DamageSpecifier(blunt, left), ignoreResistances: true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() => Assert.That(entities.HasComponent<WGProteanDormantComponent>(mob), "a shape at its limit should collapse the body"));

        await pair.CleanReturnAsync();
    }

    /// <summary>An animal shape takes nothing from vacuum, cold or a lack of food and air, though a real one does.</summary>
    [Test]
    public async Task AnimalNeedsNothingTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        EntityUid mob = default, shape = default, mouse = default;

        await server.WaitPost(() => mob = entities.SpawnAttachedTo(Protean, map.GridCoords));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<WGProteanFormsSystem>().TrySelectAnimal(mob, "MobMouse"));
            var query = entities.EntityQueryEnumerator<WGProteanFormComponent>();
            while (query.MoveNext(out var uid, out var form))
            {
                if (form.Body == mob)
                    shape = uid;
            }

            // The test map has no air.
            mouse = entities.SpawnAttachedTo("MobMouse", map.GridCoords);
            foreach (var uid in new[] { shape, mouse })
            {
                Assert.That(entities.HasComponent<TemperatureComponent>(uid));
                entities.System<TemperatureSystem>().ForceChangeTemperature(uid, 100f);
            }

            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<Content.Server.Body.Components.RespiratorComponent>(shape), Is.False);
                Assert.That(entities.HasComponent<Content.Shared.Nutrition.Components.HungerComponent>(shape), Is.False);
                Assert.That(entities.HasComponent<Content.Shared.Nutrition.Components.ThirstComponent>(shape), Is.False);
            });
        });
        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<DamageableComponent>(mouse).TotalDamage.Float(), Is.GreaterThan(0f), "the test needs a place that hurts a mouse");
            Assert.That(entities.GetComponent<DamageableComponent>(shape).TotalDamage.Float(), Is.Zero, "a Protean shaped like one feels none of it");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Being hurt, striking, shooting and throwing each break a copy and leave the Protean staggered.</summary>
    [Test]
    [TestCase("hurt")]
    [TestCase("strike")]
    [TestCase("shoot")]
    [TestCase("throw")]
    public async Task MimicBreaksTest(string how)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        EntityUid mob = default;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            // The test map has no air, and only the test's own damage should count.
            entities.EnsureComponent<Content.Server.Atmos.Components.PressureImmunityComponent>(mob);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var target = entities.SpawnAttachedTo("Wrench", map.GridCoords);
            entities.System<WGNanomassSystem>().SetMass(mob, 100f);
            Assert.That(entities.System<WGProteanFormsSystem>().TryMimic((mob, entities.GetComponent<WGProteanFormsComponent>(mob)), target));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<ChameleonDisguisedComponent>(mob), "it should hold the copy until then");
            switch (how)
            {
                case "hurt":
                    // Through the disguise, as a blow lands.
                    var disguise = entities.GetComponent<ChameleonDisguisedComponent>(mob).Disguise;
                    var blunt = server.ProtoMan.Index<DamageTypePrototype>("Blunt");
                    entities.System<DamageableSystem>().TryChangeDamage(disguise, new DamageSpecifier(blunt, 5f), ignoreResistances: true);
                    break;
                case "strike":
                    var attack = new MeleeAttackEvent(mob);
                    entities.EventBus.RaiseLocalEvent(mob, ref attack);
                    break;
                case "shoot":
                    var gun = entities.SpawnAttachedTo("WeaponPistolMk58", map.GridCoords);
                    var shot = new SelfBeforeGunShotEvent(mob, (gun, entities.GetComponent<Content.Shared.Weapons.Ranged.Components.GunComponent>(gun)), new());
                    entities.EventBus.RaiseLocalEvent(mob, shot);
                    break;
                default:
                    var hands = entities.System<HandsSystem>();
                    var held = entities.SpawnAttachedTo("Screwdriver", map.GridCoords);
                    Assert.That(hands.TryPickupAnyHand(mob, held, checkActionBlocker: false));
                    hands.ThrowHeldItem(mob, map.GridCoords.Offset(new System.Numerics.Vector2(2f, 0f)));
                    break;
            }
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<ChameleonDisguisedComponent>(mob), Is.False, "the copy should break");
            Assert.That(entities.HasComponent<WGProteanMimicComponent>(mob), Is.False);
            Assert.That(entities.HasComponent<KnockedDownComponent>(mob), "it should be left staggered");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>On someone's back, every shape is refused for that reason and not for its plates.</summary>
    [Test]
    public async Task WornRefusalTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var forms = entities.System<WGProteanFormsSystem>();
        EntityUid mob = default, host = default, wrench = default;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            host = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            wrench = entities.SpawnAttachedTo("Wrench", map.GridCoords);
            var minds = entities.System<SharedMindSystem>();
            var session = pair.Player!;
            minds.WipeMind(session.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, mob);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            var comp = new Entity<WGProteanFormsComponent>(mob, entities.GetComponent<WGProteanFormsComponent>(mob));
            Assert.That(forms.TryPuddle(comp), Is.Null);
            Assert.That(forms.TryMimic(comp, wrench), Is.False);
            var animal = new WGProteanMimicAnimalActionEvent { Performer = mob };
            entities.EventBus.RaiseLocalEvent(mob, animal);
            Assert.That(animal.Handled, Is.False, "the animals shouldn't even open");
        });
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            var popups = pair.Client.System<PopupSystem>().WorldLabels.ToArray();
            Assert.That(popups.Single(p => p.Text.Contains("someone's back")).Repeats, Is.EqualTo(3), "all three should say why");
            Assert.That(popups.Any(p => p.Text.Contains("plates in first")), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every animal names a real polymorph into a real mob, and no person.</summary>
    [Test]
    public async Task AnimalsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var forms = server.ProtoMan.Index<EntityPrototype>(Protean).Components["WGProteanForms"].Component as WGProteanFormsComponent;
            Assert.That(forms!.Animals, Has.Count.EqualTo(10));
            Assert.Multiple(() =>
            {
                foreach (var (mob, polymorph) in forms.Animals)
                {
                    Assert.That(server.ProtoMan.TryIndex(polymorph, out var proto), $"{polymorph} is missing");
                    Assert.That(proto!.Configuration.Forced && !proto.Configuration.TransferDamage, $"{polymorph} lost its configuration");
                    Assert.That(proto!.Configuration.Entity, Is.EqualTo(mob.Id));
                    Assert.That(server.ProtoMan.Index(mob).TryGetComponent<Content.Shared.Humanoid.HumanoidAppearanceComponent>(out _, factory), Is.False);
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
