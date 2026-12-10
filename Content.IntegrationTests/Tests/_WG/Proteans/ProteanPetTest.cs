using System.Linq;
using System.Numerics;
using Content.Server._WG.Proteans;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Proteans;
using Content.Shared.Atmos;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>A Protean's sludge pet: splitting it off, recalling it, losing it, focusing on it and its hat.</summary>
[TestFixture]
[TestOf(typeof(WGProteanPetSystem))]
public sealed class ProteanPetTest
{
    private const string Protean = "MobWGProtean";
    private const float PetMass = 15f;

    /// <summary>A Protean in godmode with a full load of mass, on a breathable plating floor.</summary>
    private static async Task<(EntityUid Mob, TestMapData Map)> Spawn(Pair.TestPair pair)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            entities.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
            var maps = entities.System<SharedMapSystem>();
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = -3; x <= 9; x++)
            for (var y = -3; y <= 3; y++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(plating));

            mob = entities.SpawnEntity(Protean, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            entities.System<SharedGodmodeSystem>().EnableGodmode(mob);
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => entities.System<WGNanomassSystem>().SetMass(mob, 100f));
        return (mob, map);
    }

    /// <summary>Raises the split action on the Protean and returns the pet.</summary>
    private static EntityUid Split(IEntityManager entities, EntityUid mob)
    {
        var ev = new WGProteanPetSplitActionEvent { Performer = mob };
        entities.EventBus.RaiseLocalEvent(mob, ev);
        Assert.That(ev.Handled, "the pet should split off");
        var pet = entities.GetComponent<WGProteanPetsComponent>(mob).Pet;
        Assert.That(pet, Is.Not.Null, "the Protean should know its pet");
        return pet!.Value;
    }

    private static void Hit(IEntityManager entities, IPrototypeManager protos, EntityUid uid, float amount)
    {
        var blunt = protos.Index<DamageTypePrototype>("Blunt");
        entities.System<DamageableSystem>().TryChangeDamage(uid, new DamageSpecifier(blunt, amount), true);
    }

    /// <summary>Splitting takes the pet's mass, gives one pet at a time, and the pet keeps up with the Protean.</summary>
    [Test]
    public async Task SplitTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, map) = await Spawn(pair);
        var nanomass = entities.System<WGNanomassSystem>();
        EntityUid pet = default;

        await server.WaitAssertion(() =>
        {
            var before = nanomass.GetMass(mob);
            pet = Split(entities, mob);
            Assert.That(before - nanomass.GetMass(mob), Is.EqualTo(PetMass).Within(0.01f), "the pet takes its share of mass");
            Assert.That(entities.GetComponent<WGProteanPetComponent>(pet).Mass, Is.EqualTo(PetMass).Within(0.01f));

            var again = new WGProteanPetSplitActionEvent { Performer = mob };
            entities.EventBus.RaiseLocalEvent(mob, again);
            Assert.That(again.Handled, Is.False, "only one pet at a time");

            entities.System<SharedTransformSystem>().SetCoordinates(mob, map.GridCoords.Offset(new Vector2(6.5f, 0.5f)));
        });

        await pair.RunSeconds(8f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.EntityExists(pet), "the pet should still be out");
            var xforms = entities.System<SharedTransformSystem>();
            var distance = (xforms.GetWorldPosition(pet) - xforms.GetWorldPosition(mob)).Length();
            Assert.That(distance, Is.LessThan(2.5f), "the pet should have followed the Protean");
            Assert.That(nanomass.GetMass(mob), Is.LessThan(100f - PetMass), "the pet costs upkeep while it is out");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A recalled pet rolls back and its mass rejoins the Protean.</summary>
    [Test]
    public async Task RecallTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, _) = await Spawn(pair);
        var nanomass = entities.System<WGNanomassSystem>();
        EntityUid pet = default;
        var before = 0f;

        await server.WaitAssertion(() =>
        {
            before = nanomass.GetMass(mob);
            pet = Split(entities, mob);
            var recall = new WGProteanPetRecallActionEvent { Performer = mob };
            entities.EventBus.RaiseLocalEvent(mob, recall);
            Assert.That(recall.Handled, "the recall should go out");
        });

        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(pet) || entities.IsQueuedForDeletion(pet), "the pet should have rejoined");
            Assert.That(entities.GetComponent<WGProteanPetsComponent>(mob).Pet, Is.Null);
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(before).Within(1f), "the pet's mass should come back");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A destroyed pet spills what it carried as slurry.</summary>
    [Test]
    public async Task DestroyedPetSpillsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, _) = await Spawn(pair);
        EntityUid pet = default;
        var slurry = 0f;

        await server.WaitAssertion(() =>
        {
            slurry = entities.EntityQuery<WGProteanSlurryComponent>().Sum(s => s.Mass);
            pet = Split(entities, mob);
            Hit(entities, server.ProtoMan, pet, 20f);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(pet) || entities.IsQueuedForDeletion(pet), "the pet should be destroyed");
            Assert.That(entities.EntityQuery<WGProteanSlurryComponent>().Sum(s => s.Mass) - slurry,
                Is.EqualTo(PetMass).Within(0.01f), "the pet's mass should spill as slurry");
            Assert.That(entities.GetComponent<WGProteanPetsComponent>(mob).Pet, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Focus moves the player into the pet and back, the mind staying with the body; a pet destroyed while focused
    /// sends the player home, and so does the body collapsing.
    /// </summary>
    [Test]
    public async Task FocusTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, _) = await Spawn(pair);
        var session = pair.Player!;
        var minds = entities.System<SharedMindSystem>();
        EntityUid mindId = default;
        EntityUid pet = default;

        await server.WaitAssertion(() =>
        {
            mindId = minds.GetOrCreateMind(session.UserId);
            minds.TransferTo(mindId, mob);
            Assert.That(session.AttachedEntity, Is.EqualTo(mob));

            pet = Split(entities, mob);
            var focus = new WGProteanPetFocusActionEvent { Performer = mob };
            entities.EventBus.RaiseLocalEvent(mob, focus);
            Assert.That(focus.Handled, "focus should move into the pet");

            var mind = entities.GetComponent<MindComponent>(mindId);
            Assert.That(session.AttachedEntity, Is.EqualTo(pet), "the player should be in the pet");
            Assert.That(mind.OwnedEntity, Is.EqualTo(mob), "the mind should stay with the body");
            Assert.That(mind.VisitingEntity, Is.EqualTo(pet));

            var back = new WGProteanPetReturnActionEvent { Performer = pet };
            entities.EventBus.RaiseLocalEvent(pet, back);
            Assert.That(back.Handled, "the pet's action should send the player back");
            Assert.That(session.AttachedEntity, Is.EqualTo(mob), "the player should be back in the body");
            Assert.That(mind.VisitingEntity, Is.Null);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            entities.System<WGProteanPetSystem>().TryFocus((mob, entities.GetComponent<WGProteanPetsComponent>(mob)));
            Assert.That(session.AttachedEntity, Is.EqualTo(pet), "the player should be in the pet again");
            Hit(entities, server.ProtoMan, pet, 20f);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(pet) || entities.IsQueuedForDeletion(pet), "the pet should be destroyed");
            Assert.That(session.AttachedEntity, Is.EqualTo(mob), "a destroyed pet should send the player home");
            Assert.That(entities.GetComponent<MindComponent>(mindId).VisitingEntity, Is.Null);

            pet = Split(entities, mob);
            entities.System<WGProteanPetSystem>().TryFocus((mob, entities.GetComponent<WGProteanPetsComponent>(mob)));
            Assert.That(session.AttachedEntity, Is.EqualTo(pet));
            entities.System<SharedGodmodeSystem>().DisableGodmode(mob);
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob), "the Protean should collapse");
            Assert.That(session.AttachedEntity, Is.EqualTo(mob), "a collapsing body should take the player back");
            Assert.That(entities.HasComponent<WGProteanDormantComponent>(mob));
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(pet) || entities.IsQueuedForDeletion(pet), "the pet should dissolve with the collapse");
            Assert.That(session.AttachedEntity, Is.EqualTo(mob));
            minds.TransferTo(mindId, null, createGhost: false);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Someone can put a hat on the pet.</summary>
    [Test]
    public async Task HatTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, map) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            var pet = Split(entities, mob);
            var coords = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            var human = entities.SpawnEntity("MobHuman", coords);
            var hat = entities.SpawnEntity("ClothingHeadHatBeret", coords);
            Assert.That(entities.System<SharedHandsSystem>().TryPickupAnyHand(human, hat), "the human should pick up the hat");

            var inventory = entities.System<InventorySystem>();
            Assert.That(inventory.TryEquip(human, pet, hat, "head"), "the hat should go on the pet");
            Assert.That(inventory.TryGetSlotEntity(pet, "head", out var worn) && worn == hat, "the pet should wear the hat");
        });

        await pair.CleanReturnAsync();
    }
}
