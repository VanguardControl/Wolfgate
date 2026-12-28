#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Blueprints;
using Content.Server._WG.Remade.Gifts;
using Content.Server.Research.Systems;
using Content.Shared._WG.Blueprints;
using Content.Shared._WG.SafetyDepositBox;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared.Lathe;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Content.Shared.UserInterface;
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

            // A server built meanwhile starts with nothing, as before, and gets the basics when hunts are back.
            var fresh = entMan.SpawnEntity("ResearchAndDevelopmentServer", ship.At(5.5f));
            var freshDb = entMan.GetComponent<TechnologyDatabaseComponent>(fresh);
            Assert.That(freshDb.UnlockedTechnologies, Is.Empty);
            scene.Cfg.SetCVar(WGBlueprintCVars.Enabled, true);
            Assert.That(freshDb.UnlockedTechnologies, Is.Not.Empty);
            Assert.That(window.Key, Is.EqualTo(WGBlueprintLocatorUiKey.Key));
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>With neither worlds nor space sites, points research takes over by itself.</summary>
    [Test]
    public async Task WithNowhereToHuntPointsResearchTakesOver()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var research = server.System<ResearchSystem>();
            Assert.That(research.WGHunting, Is.True);
            server.CfgMan.SetCVar(WGBlueprintCVars.SpaceSites, 0);
            Assert.That(research.WGHunting, Is.False, "Most technology can't be had at all.");
            server.CfgMan.SetCVar(WGBlueprintCVars.SpaceSites, WGBlueprintCVars.SpaceSites.DefaultValue);
            Assert.That(research.WGHunting, Is.True);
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
            var lathe = entMan.SpawnEntity("Protolathe", map.GridCoords);
            var box = entMan.SpawnEntity("SafetyDepositBoxLarge", map.GridCoords);
            var list = entMan.GetComponent<SafetyDepositAllowListComponent>(box);
            var recipe = proto.Index<LatheRecipePrototype>("WGPatternBurstPistol");
            entMan.GetComponent<LatheComponent>(lathe).CurrentRecipe = recipe;

            var free = entMan.SpawnEntity(recipe.Result!.Value, map.GridCoords);
            var printed = entMan.SpawnEntity(recipe.Result.Value, map.GridCoords);
            var ev = new WGLatheProducedEvent(printed);
            entMan.EventBus.RaiseLocalEvent(lathe, ref ev);

            Assert.That(entMan.HasComponent<WGRelicPrintComponent>(printed), Is.True, "A relic print isn't marked.");
            var inside = server.System<WGRelicPrintSystem>().Contents(printed);
            Assert.That(inside, Is.Not.Empty, "The pistol came without its magazine.");
            Assert.That(inside.All(uid => entMan.HasComponent<WGRelicPrintComponent>(uid)), Is.True, "What came inside a relic print isn't marked.");
            Assert.That(allowed.Accepts((box, list), free), Is.True, "The same item from elsewhere is kept out.");
            Assert.That(allowed.Accepts((box, list), printed), Is.False, "A deposit box takes a relic print.");

            // Any other recipe leaves its product alone.
            entMan.GetComponent<LatheComponent>(lathe).CurrentRecipe = proto.Index<LatheRecipePrototype>("Screwdriver");
            var tool = entMan.SpawnEntity("Screwdriver", map.GridCoords);
            var other = new WGLatheProducedEvent(tool);
            entMan.EventBus.RaiseLocalEvent(lathe, ref other);
            Assert.That(entMan.HasComponent<WGRelicPrintComponent>(tool), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An artifact opened to its last node gives up one shard its server can use, never a Forgotten one, a few times a round.</summary>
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
            var given = 0;
            for (var i = 0; i < 5; i++)
            {
                var uid = entMan.SpawnEntity("ComplexXenoArtifact", ship.At(6.5f));
                var artifact = new Entity<WGBlueprintArtifactComponent>(uid, entMan.EnsureComponent<WGBlueprintArtifactComponent>(uid));
                Assert.That(shards.TryGiveShard(artifact), Is.Null, "A closed artifact gave up a shard.");
                foreach (var node in artifacts.GetAllNodes((uid, entMan.GetComponent<XenoArtifactComponent>(uid))).ToList())
                {
                    artifacts.SetNodeUnlocked(node.Owner);
                }

                if (shards.TryGiveShard(artifact) is { } shard)
                {
                    given++;
                    var pattern = proto.Index(entMan.GetComponent<WGBlueprintShardComponent>(shard).Pattern!.Value);
                    Assert.That(pattern.Tier, Is.LessThan(3));
                    Assert.That(scene.Blueprints.IsOwned(ship.Console, pattern), Is.False);
                    Assert.That(scene.Blueprints.PrerequisitesKnown(ship.Console, pattern), Is.True);
                }

                Assert.That(shards.TryGiveShard(artifact), Is.Null, "One artifact gave up two shards.");
                entMan.DeleteEntity(uid);
            }

            Assert.That(given, Is.EqualTo(WGBlueprintCVars.ArtifactShards.DefaultValue), "A ship got more shards out of artifacts than it may, or fewer.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }
}
