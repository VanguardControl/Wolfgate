using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Proteans;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Speech;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Clumsy;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.SSDIndicator;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Content.Shared.Verbs;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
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

            mob = entities.SpawnAttachedTo(Protean, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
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

            Assert.That(entities.System<WGProteanPetSystem>().TrySplit((mob, entities.GetComponent<WGProteanPetsComponent>(mob))), Is.Null, "only one pet at a time");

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

    /// <summary>The button that splits a pet off stays put, lit and renamed while one is out; focusing is there only then.</summary>
    [Test]
    public async Task BarTest([Values] bool destroyed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var pets = entities.System<WGProteanPetSystem>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        var (mob, _) = await Spawn(pair);

        string[] Bar() => entities.System<SharedActionsSystem>().GetActions(mob)
            .Select(a => entities.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID)
            .Where(id => id?.StartsWith("ActionWGProteanPet") == true)
            .ToArray();

        (string Name, bool Lit) Button()
        {
            var (id, action) = entities.System<SharedActionsSystem>().GetActions(mob)
                .Single(a => entities.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID == "ActionWGProteanPetSplit");
            return (entities.GetComponent<MetaDataComponent>(id).EntityName, action.Toggled);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(Bar(), Is.EquivalentTo(new[] { "ActionWGProteanPetSplit" }));
            Assert.That(Button(), Is.EqualTo(("Bud", false)));
            var pet = Split(entities, mob);
            Assert.That(Bar(), Is.EquivalentTo(new[] { "ActionWGProteanPetSplit", "ActionWGProteanPetFocus" }));
            Assert.That(Button(), Is.EqualTo((loc.GetString("wg-protean-pet-back-name"), true)), "it should say it calls the pet back");
            if (destroyed)
                Hit(entities, server.ProtoMan, pet, 20f);
            else
                pets.Dissolve((pet, entities.GetComponent<WGProteanPetComponent>(pet)), true);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(Bar(), Is.EquivalentTo(new[] { "ActionWGProteanPetSplit" }));
            Assert.That(Button(), Is.EqualTo(("Bud", false)));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A player focused on the pet sees their gauge on it and is told there when their own body is hurt; back in the body,
    /// the pet has no gauge. Running thin brings them home and tells them why.
    /// </summary>
    [Test]
    public async Task FocusedWarningsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var alerts = entities.System<AlertsSystem>();
        var pets = entities.System<WGProteanPetSystem>();
        var minds = entities.System<SharedMindSystem>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        var popups = pair.Client.System<ProteanPopupProbeSystem>();
        var (mob, _) = await Spawn(pair);
        EntityUid mindId = default, pet = default;

        bool Gauge(EntityUid uid) => alerts.IsShowingAlert(uid, "WGProteanMass") || alerts.IsShowingAlert(uid, "WGProteanMassLow");

        async Task AssertTold(string key, EntityUid over)
        {
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
                Assert.That(popups.Received, Does.Contain((loc.GetString(key), entities.GetNetEntity(over))),
                    $"{key}. Received: {string.Join(" | ", popups.Received.Select(p => p.Message))}"));
        }

        await pair.Client.WaitPost(popups.Start);
        await server.WaitAssertion(() =>
        {
            mindId = minds.GetOrCreateMind(pair.Player!.UserId);
            minds.TransferTo(mindId, mob);
            entities.System<SharedGodmodeSystem>().DisableGodmode(mob);
            // A new test map's pressure hurts for a moment, which would use up the one warning in five seconds.
            entities.RemoveComponent<BarotraumaComponent>(mob);
            pet = Split(entities, mob);
            Assert.That(Gauge(pet), Is.False, "nobody is in the pet yet");
            Assert.That(pets.TryFocus((mob, entities.GetComponent<WGProteanPetsComponent>(mob))));
            Assert.That(Gauge(pet), "the gauge should come with the player");
        });
        await server.WaitPost(() => Hit(entities, server.ProtoMan, mob, 5f));
        await AssertTold("wg-protean-away-hurt", pet);

        await server.WaitAssertion(() =>
        {
            pets.Unfocus((pet, entities.GetComponent<WGProteanPetComponent>(pet)));
            Assert.That(Gauge(pet), Is.False, "the gauge goes back with the player");
            Assert.That(Gauge(mob));
            entities.DeleteEntity(pet);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            pet = Split(entities, mob);
            Assert.That(pets.TryFocus((mob, entities.GetComponent<WGProteanPetsComponent>(mob))));
            entities.System<WGNanomassSystem>().SetMass(mob, 3f);
        });
        await AssertTold("wg-protean-mass-starving", pet);
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() => Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(mob)));
        await AssertTold("wg-protean-pet-thin", mob);

        await pair.Client.WaitPost(popups.Stop);
        await server.WaitPost(() => minds.TransferTo(mindId, null, createGhost: false));
        await pair.CleanReturnAsync();
    }

    /// <summary>The same button calls the pet back: it rolls in and its mass rejoins the Protean.</summary>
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
            var recall = new WGProteanPetSplitActionEvent { Performer = mob };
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
            var nanomass = entities.System<WGNanomassSystem>();
            var full = nanomass.GetMass(mob);
            pet = Split(entities, mob);

            // Full again, so the Protean doesn't draw the spill at its feet straight back.
            nanomass.SetMass(mob, full);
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

    /// <summary>
    /// A player focused on the pet picks things up with its one clumsy hand, the ordinary way, and can't get at the
    /// Protean's harness with it.
    /// </summary>
    [Test]
    public async Task HandTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var hands = entities.System<SharedHandsSystem>();
        var interaction = entities.System<SharedInteractionSystem>();
        var (mob, _) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            var pet = Split(entities, mob);
            var coords = entities.GetComponent<TransformComponent>(pet).Coordinates;
            var wrench = entities.SpawnAttachedTo("Wrench", coords);
            var crowbar = entities.SpawnAttachedTo("Crowbar", coords);
            Assert.That(hands.EnumerateHands(pet).Count(), Is.EqualTo(1), "the pet has one hand");
            Assert.That(entities.HasComponent<ClumsyComponent>(pet), "and it is clumsy");

            interaction.UserInteraction(pet, coords, wrench);
            Assert.That(hands.IsHolding(pet, wrench), "clicking an item should pick it up");
            Assert.That(hands.TryPickupAnyHand(pet, crowbar), Is.False, "there is no second hand");

            var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value.Owner;
            Assert.Multiple(() =>
            {
                Assert.That(interaction.InRangeAndAccessible(pet, harness), Is.False, "the harness is as far out of its reach as anyone's");
                Assert.That(entities.System<SharedVerbSystem>().GetLocalVerbs(harness, pet, typeof(ActivationVerb)), Is.Empty,
                    "the pet can't open the harness's storage");
                Assert.That(hands.TryPickupAnyHand(pet, harness), Is.False, "nor take it");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>However the pet ends, what it holds and wears is left where it was.</summary>
    [Test]
    public async Task DropsItsThingsTest([Values] bool recalled)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var containers = entities.System<SharedContainerSystem>();
        var (mob, _) = await Spawn(pair);
        EntityUid pet = default, wrench = default, hat = default;

        await server.WaitAssertion(() =>
        {
            pet = Split(entities, mob);
            var coords = entities.GetComponent<TransformComponent>(pet).Coordinates;
            wrench = entities.SpawnAttachedTo("Wrench", coords);
            hat = entities.SpawnAttachedTo("ClothingHeadHatBeret", coords);
            Assert.That(entities.System<SharedHandsSystem>().TryPickupAnyHand(pet, wrench));
            Assert.That(entities.System<InventorySystem>().TryEquip(pet, hat, "head", silent: true, force: true));
            if (recalled)
                Assert.That(entities.System<WGProteanPetSystem>().Recall((mob, entities.GetComponent<WGProteanPetsComponent>(mob))));
            else
                Hit(entities, server.ProtoMan, pet, 20f);
        });

        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(pet), "the pet should be gone");
            foreach (var item in new[] { wrench, hat })
            {
                Assert.That(entities.Deleted(item), Is.False, "nothing it carried goes with it");
                Assert.That(containers.IsEntityInContainer(item), Is.False, "it should be on the floor");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The pet takes the Protean's body colour and accent; it starts out humming, and its action lets it speak plainly and hum again.</summary>
    [Test]
    public async Task AccentAndSpeechTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, _) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            entities.GetComponent<WGProteanComponent>(mob).Accent = Color.Crimson;
            var pet = Split(entities, mob);
            var look = entities.GetComponent<WGProteanPartComponent>(pet);
            Assert.That(look.Accent, Is.EqualTo(Color.Crimson));
            Assert.That(look.Body, Is.EqualTo(entities.GetComponent<HumanoidAppearanceComponent>(mob).SkinColor.WithAlpha(1f)));

            string Say()
            {
                var ev = new AccentGetEvent(pet, "Open the door");
                entities.EventBus.RaiseLocalEvent(pet, ev);
                return ev.Message;
            }

            Assert.That(Say(), Is.Not.EqualTo("Open the door"), "a new pet hums");
            entities.EventBus.RaiseLocalEvent(pet, new WGProteanPetSpeechActionEvent { Performer = pet });
            Assert.That(Say(), Is.EqualTo("Open the door"), "the action lets it speak");
            entities.EventBus.RaiseLocalEvent(pet, new WGProteanPetSpeechActionEvent { Performer = pet });
            Assert.That(Say(), Is.Not.EqualTo("Open the door"), "and hum again");

            entities.System<WGProteanPetSystem>().SetPlain((pet, entities.GetComponent<WGProteanPetComponent>(pet)), true);
            entities.System<WGProteanPetSystem>().Dissolve((pet, entities.GetComponent<WGProteanPetComponent>(pet)), true);
            pet = Split(entities, mob);
            Assert.That(Say(), Is.Not.EqualTo("Open the door"), "the next pet hums, whatever the last one did");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A body whose player is focused on the pet shows no SSD icon and says on examine that its attention is elsewhere;
    /// the pet is tinted on the client.
    /// </summary>
    [Test]
    public async Task AwakeWhileFocusedTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entities = server.EntMan;
        var minds = entities.System<SharedMindSystem>();
        var (mob, _) = await Spawn(pair);
        var line = server.ResolveDependency<ILocalizationManager>().GetString("wg-protean-pet-away-examine");
        EntityUid mindId = default, pet = default, human = default;

        bool Examined() => entities.System<ExamineSystemShared>().GetExamineText(mob, human).ToMarkup().Contains(line);

        await server.WaitAssertion(() =>
        {
            human = entities.SpawnAttachedTo("MobHuman", entities.GetComponent<TransformComponent>(mob).Coordinates);
            mindId = minds.GetOrCreateMind(pair.Player!.UserId);
            minds.TransferTo(mindId, mob);
            entities.GetComponent<WGProteanComponent>(mob).Accent = Color.Crimson;
            pet = Split(entities, mob);
            Assert.That(entities.System<WGProteanPetSystem>().TryFocus((mob, entities.GetComponent<WGProteanPetsComponent>(mob))));
            Assert.That(Examined(), "an examine should say its attention is elsewhere");
        });

        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var body = client.EntMan.GetEntity(entities.GetNetEntity(mob));
            var icon = client.EntMan.GetComponent<SSDIndicatorComponent>(body).Icon;
            bool ShowsSsd()
            {
                var ev = new GetStatusIconsEvent(new List<StatusIconData>());
                client.EntMan.EventBus.RaiseLocalEvent(body, ref ev);
                return ev.StatusIcons.Any(i => i is SsdIconPrototype proto && proto.ID == icon);
            }

            Assert.That(ShowsSsd(), Is.False, "the body should look awake");
            client.EntMan.RemoveComponent<WGProteanAwayComponent>(body);
            Assert.That(ShowsSsd(), "without the marker the same body shows as SSD");

            var sprite = client.EntMan.GetComponent<SpriteComponent>(client.EntMan.GetEntity(entities.GetNetEntity(pet)));
            var part = client.EntMan.GetComponent<WGProteanPartComponent>(client.EntMan.GetEntity(entities.GetNetEntity(pet)));
            Assert.That(part.Accent, Is.EqualTo(Color.Crimson));
            Assert.That(sprite[WGProteanPartLayers.Body].Color, Is.EqualTo(part.Body), "the pet should be in the body's colour");
        });

        await server.WaitAssertion(() =>
        {
            entities.System<WGProteanPetSystem>().Unfocus((pet, entities.GetComponent<WGProteanPetComponent>(pet)));
            Assert.That(Examined(), Is.False, "back in the body, its attention is here");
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
            var human = entities.SpawnAttachedTo("MobHuman", coords);
            var hat = entities.SpawnAttachedTo("ClothingHeadHatBeret", coords);
            Assert.That(entities.System<SharedHandsSystem>().TryPickupAnyHand(human, hat), "the human should pick up the hat");

            var inventory = entities.System<InventorySystem>();
            Assert.That(inventory.TryEquip(human, pet, hat, "head"), "the hat should go on the pet");
            Assert.That(inventory.TryGetSlotEntity(pet, "head", out var worn) && worn == hat, "the pet should wear the hat");
        });

        await pair.CleanReturnAsync();
    }
}
