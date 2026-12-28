#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Blueprints;
using Content.Server._Mono.Persistence;
using Content.Server.Cargo.Systems;
using Content.Server.Lathe;
using Content.Server.Lathe.Components;
using Content.Server.Research.Systems;
using Content.Shared._WG.Blueprints;
using Content.Shared._WG.SafetyDepositBox;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Lathe;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Content.Shared.Research.Systems;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Xenoarchaeology.Artifact;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Blueprints;

/// <summary>From a request to a printed relic: decoding, unlocking, what lasts, and points research when hunts are off.</summary>
[TestFixture]
[TestOf(typeof(WGBlueprintSystem))]
public sealed class WGBlueprintTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: BaseXenoArtifact
  id: WGBlueprintTestArtifact
  components:
  - type: XenoArtifact
    isGenerationRequired: false
";

    private const string First = "WGPatternAdminGlasses";
    private const string Second = "WGPatternRadioMic";
    private const string Forgotten = "WGPatternHandTeleporter";

    private static readonly Box2i Site = new(0, 0, 8, 8);

    /// <summary>Shards of a hunt become Constructs, the last ends the hunt, and a Construct unlocks its pattern once.</summary>
    [Test]
    public async Task ShardsBecomeConstructsThatUnlock()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var research = server.System<ResearchSystem>();
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            var blueprints = scene.Blueprints;
            var console = ship.Console;
            Assert.That(scene.Refused(ship, First, Forgotten), Is.EqualTo("wg-blueprint-locator-invalid"), "Patterns of two tiers share a request.");

            var hunt = scene.Locate(ship, [First, Second]);
            Assert.That(hunt.Shards, Has.Count.EqualTo(2));
            Assert.That(hunt.Shards.All(shard => blueprints.AtSite(hunt, shard)), Is.True, "A shard lies outside its site.");

            var constructs = new List<Entity<WGBlueprintConstructComponent>>();
            foreach (var uid in hunt.Shards.ToList())
            {
                var shard = entMan.GetComponent<WGBlueprintShardComponent>(uid);
                var made = blueprints.Decode(console, (uid, shard), proto.Index(shard.Pattern!.Value), null);
                var construct = entMan.GetComponent<WGBlueprintConstructComponent>(made);
                Assert.That(construct.Pattern, Is.EqualTo(shard.Pattern));
                constructs.Add((made, construct));
                entMan.DeleteEntity(uid);
            }

            Assert.That(scene.Hunt(ship), Is.Null, "The hunt outlived its shards.");
            Assert.That(scene.Record.Sites[0].BlueprintClaim, Is.Null, "The site stayed claimed.");

            var db = entMan.GetComponent<TechnologyDatabaseComponent>(ship.Server);
            var pattern = proto.Index(constructs[0].Comp.Pattern!.Value);
            Assert.That(blueprints.TryInsertConstruct(console, constructs[0], console), Is.True);
            var recipes = db.UnlockedRecipes;
            Assert.That(pattern.Recipes.All(r => recipes.Contains(r)), Is.True, "The pattern's recipes were not unlocked.");
            var copy = blueprints.SpawnFor("WGBlueprintConstruct", pattern, ship.At(0.5f), "wg-blueprint-construct-name");
            Assert.That(blueprints.TryInsertConstruct(console, (copy, entMan.GetComponent<WGBlueprintConstructComponent>(copy)), console), Is.False, "A known pattern used up a Construct.");

            // Tier 1 is free from the start, and so is the decoding array.
            var supported = db.SupportedDisciplines;
            var techs = db.UnlockedTechnologies;
            var basics = proto.EnumeratePrototypes<TechnologyPrototype>().Where(t => t.Tier == 1 && !t.Hidden && supported.Contains(t.Discipline)).ToList();
            Assert.That(basics, Is.Not.Empty);
            Assert.That(basics.All(t => techs.Contains(t.ID)), Is.True, "A tier-1 technology was not unlocked at map init.");
            Assert.That(basics.All(t => !research.WGCanBeStolen(t.ID)), Is.True, "What every server starts with can be stolen for good.");
            Assert.That(recipes, Does.Contain("WGDecodingArrayCircuitboard"));

            // A technology behind another can't be hunted yet, but a Construct of it works.
            var blocked = proto.EnumeratePrototypes<WGBlueprintPatternPrototype>()
                .First(p => p.Technology != null && blueprints.Fits(console, p) && !blueprints.PrerequisitesKnown(console, p));
            Assert.That(scene.Refused(ship, blocked.ID), Is.EqualTo("wg-blueprint-locator-prerequisites"));
            var tech = proto.Index(blocked.Technology!.Value);
            Assert.That(research.IsTechnologyAvailable(db, tech), Is.False, "Points can buy a technology that has to be hunted.");
            var traded = blueprints.SpawnFor("WGBlueprintConstruct", blocked, ship.At(0.5f), "wg-blueprint-construct-name");
            Assert.That(blueprints.TryInsertConstruct(console, (traded, entMan.GetComponent<WGBlueprintConstructComponent>(traded)), console), Is.True);
            Assert.That(db.UnlockedTechnologies, Does.Contain(tech.ID));

            // A faction's technology isn't offered to a server without its discipline.
            var foreign = proto.EnumeratePrototypes<WGBlueprintPatternPrototype>()
                .First(p => p.Technology is { } t && proto.Index(t).GetAllDisciplines().All(d => !supported.Contains(d)));
            Assert.That(blueprints.Fits(console, foreign), Is.False);

            // Nor does a Construct of it teach one, and it stays whole for a server that can use it.
            var kept = blueprints.SpawnFor("WGBlueprintConstruct", foreign, ship.At(0.5f), "wg-blueprint-construct-name");
            Assert.That(blueprints.TryInsertConstruct(console, (kept, entMan.GetComponent<WGBlueprintConstructComponent>(kept)), console), Is.False);
            Assert.That(entMan.IsQueuedForDeletion(kept), Is.False, "A server that can't use a Construct used it up.");
            Assert.That(db.UnlockedTechnologies, Does.Not.Contain(foreign.Technology!.Value.Id));
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>A shard is read into a Construct in the user's hands. Hunts switched off meanwhile leave it a shard.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task SwitchingHuntsOffStopsADecode(bool switchedOff)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;
        EntityUid user = default, shard = default;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            // Short enough that a body on a hull without air takes no harm, which would break it off.
            ship.Console.Comp.DecodeTimes = new[] { 0.2f };
            user = entMan.SpawnAttachedTo("MobHuman", ship.At(2.5f));
            shard = scene.Blueprints.SpawnFor("WGBlueprintShard", server.ProtoMan.Index<WGBlueprintPatternPrototype>(First), ship.At(2.5f), "wg-blueprint-shard-name");
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, shard), Is.True);
            entMan.EventBus.RaiseLocalEvent(ship.Console.Owner, new InteractUsingEvent(user, shard, ship.Console.Owner, ship.At(1.5f)));
            Assert.That(entMan.GetComponent<DoAfterComponent>(user).DoAfters, Has.Count.EqualTo(1), "The console doesn't read the shard.");
            if (switchedOff)
                scene.Cfg.SetCVar(WGBlueprintCVars.Enabled, false);
        });

        await WGBlueprintScene.RunUntil(pair, () => entMan.GetComponent<DoAfterComponent>(user).DoAfters.Values.All(doAfter => doAfter.Completed || doAfter.Cancelled),
            "The console never finished with the shard.");
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(shard), Is.EqualTo(!switchedOff));
            Assert.That(entMan.AllEntities<WGBlueprintConstructComponent>().Count(), Is.EqualTo(switchedOff ? 0 : 1));
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>Switched off, a running hunt ends, the old window opens and points buy technology again; switched on, all is as it was.</summary>
    [Test]
    public async Task OneSwitchBringsPointsResearchBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var research = server.System<ResearchSystem>();
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            scene.Cfg.SetCVar(WGBlueprintCVars.FeeRecovered, 100);
            research.ModifyServerPoints(ship.Server, 1000 - scene.Points(ship));
            var shard = scene.Locate(ship, [First]).Shards.Single();
            Assert.That(scene.Points(ship), Is.EqualTo(900));
            var window = entMan.GetComponent<ActivatableUIComponent>(ship.Console);
            Assert.That(window.Key, Is.EqualTo(WGBlueprintLocatorUiKey.Key));

            scene.Cfg.SetCVar(WGBlueprintCVars.Enabled, false);
            Assert.That(scene.Hunt(ship), Is.Null, "A hunt runs on with hunts switched off.");
            Assert.That(scene.Points(ship), Is.EqualTo(1000), "The fee of a hunt that was switched off didn't come back.");
            Assert.That(entMan.IsQueuedForDeletion(shard) || entMan.Deleted(shard), Is.True);
            Assert.That(window.Key, Is.EqualTo(ResearchConsoleUiKey.Key), "The points window doesn't open.");
            Assert.That(scene.Refused(ship, First), Is.EqualTo("wg-blueprint-locator-off"));

            var db = entMan.GetComponent<TechnologyDatabaseComponent>(ship.Server);
            var known = db.UnlockedTechnologies;
            var supported = db.SupportedDisciplines;
            var next = proto.EnumeratePrototypes<TechnologyPrototype>().First(t => t.Tier > 1 && !t.Hidden && supported.Contains(t.Discipline)
                && !known.Contains(t.ID) && t.TechnologyPrerequisites.All(p => known.Contains(p)));
            Assert.That(research.IsTechnologyAvailable(db, next), Is.True, "Points can't buy technology with hunts off.");
            scene.Cfg.SetCVar(WGBlueprintCVars.PriceDropStart, -2f);
            scene.Cfg.SetCVar(WGBlueprintCVars.PriceDropEnd, -1f);
            Assert.That(scene.Blueprints.Price(ship.Server, next), Is.EqualTo(next.Cost), "The round cuts prices with hunts off.");
            Assert.That(scene.Blueprints.TryBuy(ship.Console, ship.Console, next.ID, int.MaxValue, out var refused), Is.False);
            Assert.That(refused, Is.EqualTo("wg-blueprint-locator-off"));
            Assert.That(research.IsTechnologyAvailable(db, proto.Index<TechnologyPrototype>("SmartWeaponry")), Is.True, "What hunts would find can't be bought with them off.");
            Assert.That(research.WGIsShelved("DataFarmingTechnology"), Is.False);

            // A server built meanwhile starts with nothing, as before, and gets the basics when hunts are back.
            var fresh = entMan.SpawnAttachedTo("ResearchAndDevelopmentServer", ship.At(5.5f));
            var freshDb = entMan.GetComponent<TechnologyDatabaseComponent>(fresh);
            Assert.That(freshDb.UnlockedTechnologies, Is.Empty);
            scene.Cfg.SetCVar(WGBlueprintCVars.Enabled, true);
            Assert.That(freshDb.UnlockedTechnologies, Is.Not.Empty);
            Assert.That(window.Key, Is.EqualTo(WGBlueprintLocatorUiKey.Key));
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Nothing is written into a console or research server on a map that is being edited, whatever mode the round is in. Both
    /// follow the mode from map init on, and a console saved with the other window opens the right one.
    /// </summary>
    [Test]
    public async Task AMapBeingEditedIsLeftAlone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var maps = server.System<SharedMapSystem>();
            scene.Cfg.SetCVar(WGBlueprintCVars.Enabled, false);
            var map = maps.CreateMap(out var mapId, runMapInit: false);
            var console = entMan.SpawnAttachedTo("ComputerResearchAndDevelopment", new EntityCoordinates(map, 0f, 0f));
            var window = entMan.GetComponent<ActivatableUIComponent>(console);
            var db = entMan.GetComponent<TechnologyDatabaseComponent>(entMan.SpawnAttachedTo("ResearchAndDevelopmentServer", new EntityCoordinates(map, 2f, 0f)));
            Assert.That(window.Key, Is.EqualTo(WGBlueprintLocatorUiKey.Key), "A console is changed as it is placed.");
            scene.Cfg.SetCVar(WGBlueprintCVars.Enabled, true);
            Assert.That(db.UnlockedTechnologies, Is.Empty, "Technology is written into the map.");
            scene.Cfg.SetCVar(WGBlueprintCVars.Enabled, false);
            Assert.That(window.Key, Is.EqualTo(WGBlueprintLocatorUiKey.Key), "The window is written into the map.");

            maps.InitializeMap(mapId);
            Assert.That(window.Key, Is.EqualTo(ResearchConsoleUiKey.Key), "A console on a new map opens the wrong window.");
            scene.Cfg.SetCVar(WGBlueprintCVars.Enabled, true);
            Assert.That(window.Key, Is.EqualTo(WGBlueprintLocatorUiKey.Key));
            Assert.That(db.UnlockedTechnologies, Is.Not.Empty);

            window.Key = ResearchConsoleUiKey.Key;
            entMan.EventBus.RaiseLocalEvent(console, new BeforeActivatableUIOpenEvent(console));
            Assert.That(window.Key, Is.EqualTo(WGBlueprintLocatorUiKey.Key), "A saved console opens the window it was saved with.");
            entMan.DeleteEntity(map);
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>Without worlds points research takes over by itself, however many derelicts there may be, unless the server wants those alone.</summary>
    [Test]
    public async Task WithoutWorldsPointsResearchTakesOver()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var research = server.System<ResearchSystem>();
            server.System<WGBlueprintSystem>().UpdateMode();
            Assert.That(research.WGHunting, Is.False, "A round without worlds hunts on a handful of derelicts.");
            server.CfgMan.SetCVar(WGBlueprintCVars.SpaceOnly, true);
            Assert.That(research.WGHunting, Is.True);
            server.CfgMan.SetCVar(WGBlueprintCVars.SpaceSites, 0);
            Assert.That(research.WGHunting, Is.False, "Hunts are on with nowhere to hunt.");
            server.CfgMan.SetCVar(WGBlueprintCVars.SpaceSites, WGBlueprintCVars.SpaceSites.DefaultValue);
            server.CfgMan.SetCVar(WGBlueprintCVars.SpaceOnly, WGBlueprintCVars.SpaceOnly.DefaultValue);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An item from a relic's recipe is marked with all in it and no deposit box takes it; the same item from elsewhere is free.</summary>
    [Test]
    public async Task ARelicPrintLastsOneRound()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var allowed = server.System<SafetyDepositAllowListSystem>();
            var lathe = entMan.SpawnAttachedTo("Protolathe", map.GridCoords);
            var box = entMan.SpawnAttachedTo("SafetyDepositBoxLarge", map.GridCoords);
            var list = entMan.GetComponent<SafetyDepositAllowListComponent>(box);
            var recipe = proto.Index<LatheRecipePrototype>("WGPatternBurstPistol");

            // The lathe finishes a print itself, as it does in play.
            EntityUid Print(string id, string product)
            {
                var before = entMan.AllEntities<MetaDataComponent>().Select(ent => ent.Owner).ToHashSet();
                entMan.GetComponent<LatheComponent>(lathe).CurrentRecipe = proto.Index<LatheRecipePrototype>(id);
                entMan.EnsureComponent<LatheProducingComponent>(lathe);
                server.System<LatheSystem>().FinishProducing(lathe);
                return entMan.AllEntities<MetaDataComponent>()
                    .Single(ent => !before.Contains(ent.Owner) && ent.Comp.EntityPrototype?.ID == product).Owner;
            }

            var free = entMan.SpawnAttachedTo(recipe.Result!.Value, map.GridCoords);
            var printed = Print(recipe.ID, recipe.Result.Value);

            Assert.That(entMan.HasComponent<WGRelicPrintComponent>(printed), Is.True, "A relic print isn't marked.");
            var inside = server.System<WGRelicPrintSystem>().Contents(printed);
            Assert.That(inside, Is.Not.Empty, "The pistol came without its magazine.");
            Assert.That(inside.All(uid => entMan.HasComponent<WGRelicPrintComponent>(uid)), Is.True, "What came inside a relic print isn't marked.");
            Assert.That(allowed.Accepts((box, list), free), Is.True, "The same item from elsewhere is kept out.");
            Assert.That(allowed.Accepts((box, list), printed), Is.False, "A deposit box takes a relic print.");

            // Any other recipe leaves its product alone.
            Assert.That(entMan.HasComponent<WGRelicPrintComponent>(Print("Screwdriver", "Screwdriver")), Is.False);

            // Rounds only exist once they leave their box, whether taken by a gun or ejected by hand.
            var rounds = Print("WGPatternEmpAmmoSmg46", "AmmoBox46x30mmEmp");
            var plain = entMan.SpawnAttachedTo("AmmoBox46x30mmEmp", map.GridCoords);
            var ordinary = EntityUid.Invalid;
            foreach (var (source, marked) in new[] { (rounds, true), (plain, false) })
            {
                var taken = new TakeAmmoEvent(1, new List<(EntityUid? Entity, IShootable Shootable)>(), map.GridCoords, null);
                entMan.EventBus.RaiseLocalEvent(source, taken);
                var round = taken.Ammo.Single().Entity!.Value;
                Assert.That(entMan.HasComponent<WGRelicPrintComponent>(round), Is.EqualTo(marked));

                // Somebody without a free hand cycles it onto the floor.
                var kind = entMan.GetComponent<MetaDataComponent>(round).EntityPrototype;
                var before = entMan.AllEntities<MetaDataComponent>().Select(ent => ent.Owner).ToHashSet();
                entMan.EventBus.RaiseLocalEvent(source, new UseInHandEvent(lathe));
                var ejected = entMan.AllEntities<MetaDataComponent>()
                    .Single(ent => !before.Contains(ent.Owner) && ent.Comp.EntityPrototype == kind).Owner;
                Assert.That(entMan.HasComponent<WGRelicPrintComponent>(ejected), Is.EqualTo(marked));
                ordinary = round;
            }

            // A round somebody loaded into the printed box comes out as it went in, whichever way.
            foreach (var byHand in new[] { false, true })
            {
                entMan.EventBus.RaiseLocalEvent(rounds, new InteractUsingEvent(lathe, ordinary, rounds, map.GridCoords));
                Assert.That(entMan.GetComponent<BallisticAmmoProviderComponent>(rounds).Entities, Is.EqualTo(new[] { ordinary }), "Test setup: the round was not loaded.");
                if (byHand)
                    entMan.EventBus.RaiseLocalEvent(rounds, new UseInHandEvent(lathe));
                else
                    entMan.EventBus.RaiseLocalEvent(rounds, new TakeAmmoEvent(1, new List<(EntityUid? Entity, IShootable Shootable)>(), map.GridCoords, null));
                Assert.That(entMan.GetComponent<BallisticAmmoProviderComponent>(rounds).Entities, Is.Empty);
                Assert.That(entMan.HasComponent<WGRelicPrintComponent>(ordinary), Is.False, "An ordinary round came out of a relic's box marked.");
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A client is told on joining and at each change, and has the console open the same window as the server.</summary>
    [Test]
    public async Task ClientsFollowTheSwitch()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var console = NetEntity.Invalid;

        async Task Expect(bool hunting)
        {
            Enum key = hunting ? WGBlueprintLocatorUiKey.Key : ResearchConsoleUiKey.Key;
            var told = !hunting;
            Enum? opens = null;
            for (var tick = 0; tick < 300; tick++)
            {
                await client.WaitPost(() =>
                {
                    told = client.System<SharedResearchSystem>().WGHunting;
                    opens = client.EntMan.TryGetEntity(console, out var uid) && client.EntMan.TryGetComponent(uid.Value, out ActivatableUIComponent? window)
                        ? window.Key
                        : null;
                });
                if (told == hunting && key.Equals(opens))
                    return;

                await pair.RunTicksSync(1);
            }

            Assert.Fail($"With hunts {(hunting ? "on" : "off")}, the client was told {told} and would open {opens?.ToString() ?? "nothing, as it has no console"}.");
        }

        // The pool's rounds have no worlds, so this client joined a server that runs on points.
        await server.WaitPost(() =>
        {
            server.System<WGBlueprintSystem>().UpdateMode();
            var uid = server.EntMan.SpawnAttachedTo("ComputerResearchAndDevelopment", map.GridCoords);
            server.System<SharedTransformSystem>().AnchorEntity(uid, server.EntMan.GetComponent<TransformComponent>(uid));
            server.PlayerMan.SetAttachedEntity(pair.Player!, server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords));
            console = server.EntMan.GetNetEntity(uid);
        });
        await Expect(false);
        await server.WaitPost(() => server.CfgMan.SetCVar(WGBlueprintCVars.SpaceOnly, true));
        await Expect(true);
        await server.WaitPost(() => server.CfgMan.SetCVar(WGBlueprintCVars.SpaceOnly, WGBlueprintCVars.SpaceOnly.DefaultValue));
        await Expect(false);

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>What a character keeps for the next round leaves relic prints behind, inside it too.</summary>
    [Test]
    public async Task ARelicPrintIsNotKeptForTheNextRound()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var profiles = server.System<PersistentProfileSystem>();
            var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            var bag = entMan.SpawnAttachedTo("ClothingBackpack", map.GridCoords);
            var relic = entMan.SpawnAttachedTo("Screwdriver", map.GridCoords);
            entMan.EnsureComponent<WGRelicPrintComponent>(relic);
            Assert.That(server.System<SharedStorageSystem>().Insert(bag, relic, out _, playSound: false), Is.True);
            var loose = entMan.SpawnAttachedTo("Wrench", map.GridCoords);
            entMan.EnsureComponent<WGRelicPrintComponent>(loose);

            Assert.That(profiles.SaveRoundEndItems(body, new[] { loose }), Is.False, "A relic print was kept for the next round.");
            Assert.That(profiles.SaveRoundEndItems(body, new[] { bag }), Is.True, "The bag was not kept.");
            Assert.That(entMan.Deleted(relic), Is.True, "A relic print was kept inside a bag.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// An artifact opened to its last node gives up one Lost shard its server can use, a few times a round and never the same
    /// twice. It pays twice the points of a round without hunts and sells for the same.
    /// </summary>
    [Test]
    public async Task AnOpenedArtifactGivesUpAShard()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            var artifacts = server.System<SharedXenoArtifactSystem>();
            var shards = server.System<WGBlueprintArtifactSystem>();
            var given = new List<string>();
            for (var i = 0; i < 5; i++)
            {
                var uid = entMan.SpawnAttachedTo("WGBlueprintTestArtifact", ship.At(6.5f));
                var artifact = (Entity<XenoArtifactComponent>) (uid, entMan.GetComponent<XenoArtifactComponent>(uid));
                Assert.That(artifacts.AddNode(artifact.AsNullable(), "XenoArtifactEffectGoodFeeling", out var one, false), Is.True);
                Assert.That(artifacts.AddNode(artifact.AsNullable(), "XenoArtifactBecomeLamp", out var two, false), Is.True);
                artifacts.AddEdge(artifact.AsNullable(), one!.Value, two!.Value);

                // As when somebody has set off the triggers of a node and its time is up.
                List<EntityUid> Open()
                {
                    var before = entMan.AllEntities<WGBlueprintShardComponent>().Select(ent => ent.Owner).ToHashSet();
                    var unlocking = entMan.EnsureComponent<XenoArtifactUnlockingComponent>(uid);
                    unlocking.TriggeredNodeIndexes.Add(artifacts.GetIndex(artifact, one.Value));
                    if (!one.Value.Comp.Locked)
                        unlocking.TriggeredNodeIndexes.Add(artifacts.GetIndex(artifact, two.Value));
                    artifacts.FinishUnlockingState((uid, unlocking, artifact.Comp));
                    return entMan.AllEntities<WGBlueprintShardComponent>().Select(ent => ent.Owner).Where(ent => !before.Contains(ent)).ToList();
                }

                Assert.That(Open(), Is.Empty, "An artifact gave up a shard before its last node.");
                Assert.That(one.Value.Comp.Locked, Is.False);
                var dropped = Open();
                Assert.That(two.Value.Comp.Locked, Is.False);
                Assert.That(dropped, Has.Count.LessThanOrEqualTo(1));
                foreach (var shard in dropped)
                {
                    var pattern = proto.Index(entMan.GetComponent<WGBlueprintShardComponent>(shard).Pattern!.Value);
                    Assert.That(pattern.Technology, Is.Not.Null);
                    Assert.That(pattern.Tier, Is.EqualTo(2));
                    Assert.That(scene.Blueprints.IsOwned(ship.Console, pattern), Is.False);
                    // One it is ready for comes first.
                    if (given.Count == 0)
                        Assert.That(scene.Blueprints.PrerequisitesKnown(ship.Console, pattern), Is.True);
                    given.Add(pattern.ID);
                }

                Assert.That(shards.TryGiveShard((uid, entMan.GetComponent<WGBlueprintArtifactComponent>(uid))), Is.Null, "One artifact gave up two shards.");
                if (i == 0)
                {
                    var research = server.System<ResearchSystem>();
                    var pricing = server.System<PricingSystem>();
                    var worth = pricing.GetPrice(uid);
                    Assert.That(worth, Is.Positive);
                    Assert.That(research.WGArtifactPoints(100), Is.EqualTo(200));
                    scene.Cfg.SetCVar(WGBlueprintCVars.Enabled, false);
                    Assert.That(research.WGArtifactPoints(100), Is.EqualTo(100), "Artifacts pay more with hunts off too.");
                    Assert.That(pricing.GetPrice(uid), Is.EqualTo(worth), "An artifact sells for more or less while hunts are on.");
                    scene.Cfg.SetCVar(WGBlueprintCVars.Enabled, true);
                }

                entMan.DeleteEntity(uid);
            }

            Assert.That(given, Is.Unique, "Two artifacts held the same shard.");
            Assert.That(given, Has.Count.EqualTo(WGBlueprintCVars.ArtifactShards.DefaultValue), "A ship got more shards out of artifacts than it may, or fewer.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }
}
