#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Lobby;
using Content.Server._NF.Bank;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.BankLedger;
using Content.Server._WG.Blueprints;
using Content.Server._WG.Drydock;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Planets;
using Content.Server.Cargo.Systems;
using Content.Server.Database;
using Content.Server.Parallax;
using Content.Server.Polymorph.Systems;
using Content.Server.Power.Components;
using Content.Server.Preferences.Managers;
using Content.Server.Research.Systems;
using Content.Server.Storage.EntitySystems;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Blueprints;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.Cargo.Events;
using Content.Shared.Lock;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Preferences;
using Content.Shared.Salvage;
using Content.Shared.Wall;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests._WG.Blueprints;

/// <summary>Where a hunt goes, where it hides its shards, whose it is, how long it lasts and what it costs.</summary>
[TestFixture]
[TestOf(typeof(WGBlueprintSystem))]
public sealed class WGBlueprintHuntTest
{
    private const string First = "WGPatternAdminGlasses";
    private const string Second = "WGPatternRadioMic";
    private const string Third = "WGPatternKnockbackStick";
    private const string Fourth = "WGPatternClockworkShield";
    private const string Lost = "WGPatternMirrorShield";
    private const string Forgotten = "WGPatternHandTeleporter";

    private static readonly Box2i Site = new(0, 0, 8, 8);

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: WGVehicleTestChassis
  id: WGBlueprintTestVehicle
  components:
  - type: VehicleEnter
    interiorPath: /Maps/_WG/Vehicles/Interiors/wg_test_interior.yml
    maxPassengers: 4
    entryPoints:
    - offset: 1,0
      radius: 0.6
      interiorCoords: 1.5,1.5
";

    /// <summary>Two hunts on sites that share a chunk: it stays held until the last of them lets go, however each ends.</summary>
    [Test]
    public async Task AHuntHoldsItsGroundUntilItsSiteIsFree()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var biomes = server.System<BiomeSystem>();
        var transforms = server.System<SharedTransformSystem>();
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            // Chunks are 8 tiles wide, so the sites both stand on the one at 0, 0 and the second also on the one at 8, 0.
            scene = new WGBlueprintScene(pair, 2, new Box2i(0, 0, 6, 6), new Box2i(6, 0, 12, 6));
            entMan.AddComponent<BiomeComponent>(scene.Ground.Owner);
            var shared = Vector2i.Zero;
            var other = new Vector2i(8, 0);
            var one = scene.Ships[0];
            var two = scene.Ships[1];

            bool Held(Vector2i chunk) => biomes.WgIsHeld(scene.Ground.Owner, chunk);

            scene.Locate(one, [First]);
            Assert.That(Held(shared), Is.True, "A running hunt does not hold its site's ground.");
            scene.Locate(two, [Second]);
            Assert.That(Held(other), Is.True, "The two hunts do not hold both sites' ground.");

            // Abandoned.
            scene.Blueprints.Abandon(one.Server);
            Assert.That(Held(shared), Is.True, "Ending one hunt let go of ground another still holds.");
            Assert.That(scene.Record.Sites.All(site => !site.Cleared), Is.True, "A site nobody reached counts as searched.");

            // Its shard carried off the site: the site is given back as searched while the hunt runs on.
            var taken = scene.Hunt(two)!.Shards.Single();
            transforms.SetCoordinates(taken, two.At(0.5f));
            scene.Blueprints.TendHunts();
            Assert.That(scene.Hunt(two), Is.Not.Null, "Taking the shard off the site ended the hunt.");
            Assert.That(Held(shared) || Held(other), Is.False, "A site with no shard left in it is still held.");
            Assert.That(scene.Record.Sites.All(site => site.BlueprintClaim == null), Is.True, "A site with no shard left in it is still claimed.");
            Assert.That(scene.Record.Sites.Count(site => site.Cleared), Is.EqualTo(1), "The searched site can be hunted again at once.");
            scene.Blueprints.Abandon(two.Server);
            Assert.That(entMan.IsQueuedForDeletion(taken), Is.False, "Giving up took a shard the crew already had.");

            // The server taken apart.
            scene.Record.Sites.ForEach(site => site.Cleared = false);
            scene.Locate(two, [Second]);
            Assert.That(Held(shared), Is.True);
            entMan.DeleteEntity(two.Server);
            Assert.That(Held(shared) || Held(other), Is.False, "A server taken apart still holds ground.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Shards go in the crates of a sleeping site first, then on free floor, never all in one spot, and never in a locked
    /// crate, one that came later, or a storage nobody would look in. Arrays only rule out squares with no shard in them.
    /// </summary>
    [Test]
    public async Task ShardsGoInTheSitesOwnCratesThenOnFreeFloor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var containers = server.System<SharedContainerSystem>();
        WGBlueprintScene scene = default!;
        var crate = EntityUid.Invalid;
        var middle = new Vector2i(3, 3);

        await server.WaitPost(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            EntityUid Crate(float x, float y) => entMan.SpawnAttachedTo("CrateGenericSteel", new EntityCoordinates(scene.Ground.Owner, x, y));

            crate = Crate(1.5f, 1.5f);
            var locked = Crate(5.5f, 5.5f);
            entMan.EnsureComponent<LockComponent>(locked);
            server.System<LockSystem>().Lock(locked, null);
            entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(scene.Ground.Owner, middle.X + 0.5f, middle.Y + 0.5f));
            // Storages by their components, but no place to look for a shard.
            entMan.SpawnAttachedTo("CabinetWall", new EntityCoordinates(scene.Ground.Owner, middle.X + 0.5f, middle.Y + 0.5f));
            entMan.SpawnAttachedTo("FactionLathe", new EntityCoordinates(scene.Ground.Owner, 6.5f, 1.5f));
            entMan.SpawnAttachedTo("BorgCharger", new EntityCoordinates(scene.Ground.Owner, 6.5f, 3.5f));
            entMan.SpawnAttachedTo("Morgue", new EntityCoordinates(scene.Ground.Owner, 3.5f, 6.5f));
            scene.Blueprints.MarkHidingPlaces(scene.Ground.Owner);
            // A player's.
            Crate(1.5f, 6.5f);
        });

        // The wall has to be in the physics lookup before a tile reads as blocked.
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            // A site nobody is near is paused, crates and all.
            server.System<MetaDataSystem>().SetEntityPaused(crate, true);
            var hunt = scene.Locate(scene.Ships[0], [First, Second, Third]);

            var inCrate = 0;
            var tiles = new List<Vector2i>();
            foreach (var shard in hunt.Shards)
            {
                if (containers.TryGetContainingContainer((shard, null, null), out var container))
                {
                    Assert.That(container.Owner, Is.EqualTo(crate), "A shard is in a locked crate, one the site did not come with, or no crate at all.");
                    inCrate++;
                    continue;
                }

                tiles.Add(maps.LocalToTile(scene.Ground.Owner, scene.Ground.Comp, entMan.GetComponent<TransformComponent>(shard).Coordinates));
            }

            Assert.That(inCrate, Is.EqualTo(1), "The sleeping crate got no shard.");
            Assert.That(tiles, Has.Count.EqualTo(2));
            Assert.That(tiles, Is.Unique, "The shards on the floor lie in one spot.");
            Assert.That(tiles, Does.Not.Contain(middle), "A shard lies inside a wall.");

            Assert.That(scene.Blueprints.RuledOut(hunt, 0), Is.Empty);
            Assert.That(scene.Blueprints.RuledOut(hunt, 1), Has.Count.EqualTo(3));
            var ruledOut = scene.Blueprints.RuledOut(hunt, 20);
            Assert.That(ruledOut, Has.Count.EqualTo(12), "Many arrays leave less than a quarter of the site.");
            foreach (var tile in tiles.Append(new Vector2i(1, 1)))
            {
                Assert.That(ruledOut, Does.Not.Contain(WGBlueprintRules.SquareOf(Site, tile)), "Arrays ruled out a square with a shard in it.");
            }
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>A camp or wreck will do; a cleared site is passed over until it has filled back up, and a pocket world always is.</summary>
    [Test]
    public async Task CampsAreUsedClearedSitesRecoverAndPocketWorldsAreLeftAlone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            var site = scene.Record.Sites[0];

            site.Expeditions = false;
            Assert.That(scene.Refused(ship, First), Is.EqualTo("wg-blueprint-locator-no-site"), "A hunt took a site nothing may use.");
            site.Hideout = true;
            scene.Locate(ship, [First]);
            Assert.That(site.BlueprintClaim, Is.EqualTo(ship.Server));
            scene.Blueprints.Abandon(ship.Server);

            site.Cleared = true;
            site.ClearedAt = server.Timing.CurTime;
            Assert.That(scene.Refused(ship, First), Is.EqualTo("wg-blueprint-locator-no-site"), "A hunt took a site just cleared.");
            site.ClearedAt = server.Timing.CurTime - TimeSpan.FromHours(1);

            var network = entMan.Spawn(null, MapCoordinates.Nullspace);
            var comp = entMan.AddComponent<WGPlanetNetworkComponent>(network);
            comp.GroundMap = scene.Ground.Owner;
            comp.Surface = "WGSurfaceVestigia";
            Assert.That(scene.Refused(ship, First), Is.EqualTo("wg-blueprint-locator-no-site"), "A hunt was sent to a pocket world.");
            entMan.DeleteEntity(network);

            scene.Record.NetworkReady = false;
            Assert.That(scene.Refused(ship, First), Is.EqualTo("wg-blueprint-locator-forming"), "Nobody is told the worlds are still forming.");
            scene.Record.NetworkReady = true;

            scene.Locate(ship, [First]);
            Assert.That(site.Cleared, Is.False, "The site was not opened again.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>One hunt aboard at a time, seen from every console, and a second or rebuilt server waits like the first.</summary>
    [Test]
    public async Task TheHuntAndTheWaitBelongToTheServerAndItsShip()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var research = server.System<ResearchSystem>();
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site, new Box2i(20, 0, 28, 8));
            var ship = scene.Ships[0];
            var other = scene.AddConsole(ship, 2.5f);
            var hunt = scene.Locate(ship, [First]);
            Assert.That(scene.Blueprints.TryGetHunt(other, out _, out var seen), Is.True, "A second console doesn't show the hunt.");
            Assert.That(seen, Is.SameAs(hunt));
            Assert.That(scene.Refused(ship, Second), Is.EqualTo("wg-blueprint-locator-busy"));

            // The console that started it taken apart: the hunt goes on.
            entMan.DeleteEntity(ship.Console.Owner);
            Assert.That(scene.Hunt(ship), Is.SameAs(hunt), "The hunt went with its console.");
            ship.Console = other;

            var second = entMan.SpawnAttachedTo("ResearchAndDevelopmentServer", ship.At(3.5f));
            research.RegisterClient(other, second);
            Assert.That(scene.Refused(ship, Second), Is.EqualTo("wg-blueprint-locator-busy-aboard"), "A second server aboard runs a second hunt.");

            scene.Cfg.SetCVar(WGBlueprintCVars.WaitMinutes, 5f);
            scene.Blueprints.Abandon(ship.Server);
            entMan.DeleteEntity(ship.Server);
            ship.Server = second;
            Assert.That(scene.Refused(ship, Second), Is.EqualTo("wg-blueprint-locator-cooldown"), "Another server aboard doesn't have to wait.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>A hunt nobody flies gives its site back; once somebody was there it has its own time, and the site counts as searched.</summary>
    [Test]
    public async Task AHuntRunsOutOfTime()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            var site = scene.Record.Sites[0];

            scene.Cfg.SetCVar(WGBlueprintCVars.ArriveMinutes, 0f);
            var shard = scene.Locate(ship, [First]).Shards.Single();
            scene.Blueprints.TendHunts();
            Assert.That(scene.Hunt(ship), Is.Null, "A hunt nobody flies holds its site.");
            Assert.That(site.BlueprintClaim, Is.Null);
            Assert.That(site.Cleared, Is.False, "A site nobody reached counts as searched.");
            Assert.That(entMan.IsQueuedForDeletion(shard) || entMan.Deleted(shard), Is.True, "A late hunt left its shard at the site.");
            Assert.That(scene.State(ship.Server).Outcome, Is.Not.Null, "The console doesn't say why the hunt is over.");

            // Its ship over the site.
            scene.Cfg.SetCVar(WGBlueprintCVars.ArriveMinutes, 30f);
            var hunt = scene.Locate(ship, [First]);
            scene.Blueprints.TendHunts();
            Assert.That(hunt.EndsAt, Is.Null, "A hunt counts as arrived with its ship elsewhere.");
            server.System<SharedTransformSystem>().SetCoordinates(ship.Grid.Owner, new EntityCoordinates(scene.GroundMap, 2f, 2f));
            scene.Cfg.SetCVar(WGBlueprintCVars.SearchMinutes, 0f);
            scene.Blueprints.TendHunts();
            Assert.That(scene.Hunt(ship), Is.Null, "A search has no end.");
            Assert.That(site.Cleared, Is.True, "A searched site can be hunted again at once.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever paid may give up, and whoever has the console's access; a stranger may not, nor start one at a locked console.</summary>
    [Test]
    public async Task StrangersCantEndAHunt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var readers = server.System<AccessReaderSystem>();
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            var payer = entMan.SpawnAttachedTo("MobHuman", ship.At(2.5f));
            var stranger = entMan.SpawnAttachedTo("MobHuman", ship.At(3.5f));
            Assert.That(readers.GetMainAccessReader(ship.Console, out var found), Is.True);
            var reader = found!.Value;

            void Send<T>(EntityUid user, T message) where T : BoundUserInterfaceMessage
            {
                message.Actor = user;
                entMan.EventBus.RaiseLocalEvent(ship.Console.Owner, message);
            }

            readers.SetAccesses(reader.Owner, reader.Comp, new List<ProtoId<AccessLevelPrototype>> { "Captain" });
            Send(stranger, new WGBlueprintLocateMessage(new List<string> { First }, false));
            Assert.That(scene.Hunt(ship), Is.Null, "A stranger started a hunt at a locked console.");

            readers.SetAccesses(reader.Owner, reader.Comp, new List<ProtoId<AccessLevelPrototype>>());
            Send(payer, new WGBlueprintLocateMessage(new List<string> { First }, false));
            Assert.That(scene.Hunt(ship), Is.Not.Null, "An open console refused a hunt.");
            Send(stranger, new WGBlueprintAbandonMessage());
            Assert.That(scene.Hunt(ship), Is.Not.Null, "A stranger ended somebody else's hunt.");
            Send(payer, new WGBlueprintAbandonMessage());
            Assert.That(scene.Hunt(ship), Is.Null, "Whoever paid can't give up.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Points pay all of a Recovered fee and the share that is set of any other, and only those of the console's own ship. A site that is
    /// lost pays both parts back, and the ledger names the hunt.
    /// </summary>
    [Test]
    public async Task TheFeeIsSplitAndComesBackWhenTheSiteIsLost()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var bank = server.System<BankSystem>();
        var research = server.System<ResearchSystem>();
        var ledger = server.System<WGBankLedgerSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var session = pair.Player!;
        var slot = 0;
        var note = string.Empty;
        var flush = Task.CompletedTask;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            scene.AddSite(new Box2i(20, 0, 28, 8), DifficultyRating.Hazardous);
            var ship = scene.Ships[0];
            scene.Cfg.SetCVar(WGBlueprintCVars.PointsShare, 0.5f);
            scene.Cfg.SetCVar(WGBlueprintCVars.FeeRecovered, 300);
            scene.Cfg.SetCVar(WGBlueprintCVars.FeeLost, 400);
            note = server.ResolveDependency<ILocalizationManager>().GetString("wg-blueprint-ledger-note");

            var payer = entMan.SpawnAttachedTo("MobHuman", ship.At(2.5f));
            entMan.EnsureComponent<BankAccountComponent>(payer);
            server.PlayerMan.SetAttachedEntity(session, payer);
            var preferences = prefs.GetPreferences(session.UserId);
            slot = preferences.SelectedCharacterIndex;
            Assert.That(bank.TryBankDeposit(session, preferences, (HumanoidCharacterProfile) preferences.SelectedCharacter, 1000, out _), Is.True);

            research.ModifyServerPoints(ship.Server, 1000 - scene.Points(ship));
            scene.Locate(ship, [First], payer);
            Assert.That(scene.Points(ship), Is.EqualTo(700), "Points didn't pay all of a Recovered fee.");
            scene.Blueprints.Abandon(ship.Server, payer);
            Assert.That(scene.Points(ship), Is.EqualTo(700), "Giving up paid the fee back.");

            var hunt = scene.Locate(ship, [Lost], payer);
            Assert.That(hunt.SiteIndex, Is.EqualTo(1), "A Lost hunt took a site of the wrong rating.");
            Assert.That(scene.Points(ship), Is.EqualTo(500), "Points paid more than half of a Lost fee.");
            Assert.That(hunt.FromBank, Is.EqualTo(200));

            // Its world goes, shard and all.
            entMan.DeleteEntity(scene.GroundMap);
            scene.Blueprints.TendHunts();
            Assert.That(scene.Hunt(ship), Is.Null, "A hunt outlived its world.");
            Assert.That(scene.Points(ship), Is.EqualTo(700), "The points for a lost world didn't come back.");
            flush = ledger.FlushAsync();
        });
        await flush;

        var rows = await db.GetBankLedgerAsync(session.UserId.UserId, slot, 2);
        Assert.Multiple(() =>
        {
            Assert.That(rows.Select(row => (long) row.Amount), Is.EquivalentTo(new long[] { 200, -200 }), "The bank's half was not taken and given back.");
            Assert.That(rows.Select(row => (WGBankLedgerKind) row.Kind), Is.EquivalentTo(new[] { WGBankLedgerKind.Refund, WGBankLedgerKind.Purchase }));
            Assert.That(rows.All(row => row.Note == note), Is.True);
        });

        // A console off a ship, with no access set, leaves its server's points alone.
        await server.WaitAssertion(() =>
        {
            var ship = scene.Ships[0];
            Assert.That(scene.Blueprints.PointsUsable(ship.Console, ship.Server), Is.True);
            entMan.RemoveComponent<Content.Shared._NF.Shipyard.Components.ShuttleDeedComponent>(ship.Grid.Owner);
            Assert.That(scene.Blueprints.PointsUsable(ship.Console, ship.Server), Is.False, "Anybody can spend a shared server's points.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A hunt of every tier can go to a derelict, which stays while it matters to a player and then goes. With no room for one
    /// the request is refused before anything is paid, though a world has a free site.
    /// </summary>
    [TestCase(First, 1)]
    [TestCase(Lost, 2)]
    [TestCase(Forgotten, 3)]
    public async Task AHuntCanGoToADerelict(string pattern, int tier)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 2);
            var ship = scene.Ships[0];
            Assert.That(scene.Refused(ship, pattern), Is.EqualTo("wg-blueprint-locator-no-site"));
            Assert.That(scene.RefusedInSpace(ship, pattern), Is.EqualTo("wg-blueprint-locator-no-space"));

            scene.Cfg.SetCVar(WGBlueprintCVars.SpaceSites, 1);
            Assert.That(scene.Refused(ship, pattern), Is.EqualTo("wg-blueprint-locator-no-site"), "A crew that chose a world was sent to space.");
            var hunt = scene.Locate(ship, [pattern], inSpace: true);
            Assert.That(hunt.Tier, Is.EqualTo(tier));
            Assert.That(hunt.Derelict, Is.Not.Null, "The derelict was not built.");
            var derelict = hunt.Derelict!.Value;
            Assert.That(entMan.GetComponent<TransformComponent>(hunt.Shards.Single()).GridUid, Is.EqualTo(derelict), "The shard is not aboard.");
            if (server.System<SharedContainerSystem>().TryGetContainingContainer((hunt.Shards.Single(), null, null), out var hiding))
                Assert.That(entMan.HasComponent<WallMountComponent>(hiding.Owner), Is.False, "The shard is in a cabinet on the wall, where nobody looks.");

            // Full: refused before payment, and not sent to the world that has room.
            var site = scene.AddSite(Site, tier switch { 1 => DifficultyRating.Moderate, 2 => DifficultyRating.Hazardous, _ => DifficultyRating.Extreme });
            foreach (var fee in new[] { WGBlueprintCVars.FeeRecovered, WGBlueprintCVars.FeeLost, WGBlueprintCVars.FeeForgotten })
            {
                scene.Cfg.SetCVar(fee, 400);
            }

            var other = scene.Ships[1];
            server.System<ResearchSystem>().ModifyServerPoints(other.Server, 1000 - scene.Points(other));
            Assert.That(scene.RefusedInSpace(other, pattern), Is.EqualTo("wg-blueprint-locator-no-space"), "More derelicts than may be are out there.");
            Assert.That(scene.Points(other), Is.EqualTo(1000), "A refused request was paid for.");
            Assert.That(site.BlueprintClaim, Is.Null, "A crew that chose space was sent to a world.");

            // Nobody makes money of the hull: no drydock or chop shop breaks it, and it appraises at next to nothing.
            Assert.That(server.System<WGDrydockSystem>().IsEventGrid(derelict), Is.True, "A drydock breaks a derelict that costs less to hunt than its hull is worth.");
            Assert.That(server.System<PricingSystem>().AppraiseGrid(derelict), Is.LessThan(2500), "A derelict's hull is worth a hunt by itself.");

            scene.Blueprints.Abandon(ship.Server);
            var marker = entMan.GetComponent<WGBlueprintDerelictComponent>(hunt.Encounter!.Value);
            Assert.That(marker.Done, Is.True);
            // Once is enough: every hull takes its time to load.
            if (tier == 1)
            {
                scene.Locate(other, [pattern], inSpace: true);
                scene.Blueprints.Abandon(other.Server);
                foreach (var left in entMan.AllEntities<WGBlueprintDerelictComponent>().Where(left => left.Owner != hunt.Encounter))
                {
                    left.Comp.Quiet = TimeSpan.FromHours(-1);
                }
            }

            // Somebody's body aboard, dead or not, keeps it there.
            var body = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(derelict, entMan.GetComponent<MapGridComponent>(derelict).LocalAABB.Center));
            entMan.EnsureComponent<BankAccountComponent>(body);
            marker.Quiet = TimeSpan.FromHours(-1);
            scene.Blueprints.TendDerelicts();
            Assert.That(scene.Blueprints.InUse(derelict), Is.True);
            Assert.That(marker.Quiet, Is.Null, "A derelict with a body aboard is about to go.");
            entMan.DeleteEntity(body);

            marker.Quiet = TimeSpan.FromHours(-1);
            scene.Blueprints.TendDerelicts();
        });

        await WGBlueprintScene.RunUntil(pair, () => !entMan.AllEntities<WGBlueprintDerelictComponent>().Any(), "A finished hunt's derelict stays for good.");

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The way it goes in play: the derelict is only a point until its crew comes near, then it is built with the shards in it.
    /// Decoding a shard after the derelict is gone finishes the hunt and pays nothing back.
    /// </summary>
    [Test]
    public async Task ASimulatedDerelictIsFilledAndASuccessPaysNothingBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var transforms = server.System<SharedTransformSystem>();
        var research = server.System<ResearchSystem>();
        WGBlueprintScene scene = default!;
        WGBlueprintHunt hunt = default!;
        EntityUid body = default, shard = default;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1);
            var ship = scene.Ships[0];
            scene.Cfg.SetCVar(EncountersCVars.Simulate, true);
            scene.Cfg.SetCVar(EncountersCVars.MaterializeInterval, 0.1f);
            scene.Cfg.SetCVar(WGBlueprintCVars.SpaceSites, 1);
            scene.Cfg.SetCVar(WGBlueprintCVars.FeeRecovered, 400);
            research.ModifyServerPoints(ship.Server, 1000 - scene.Points(ship));
            body = entMan.SpawnAttachedTo("MobHuman", ship.At(2.5f));
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);

            hunt = scene.Locate(ship, [First], body, inSpace: true);
            Assert.That(scene.Points(ship), Is.EqualTo(600));
            Assert.That(hunt.Derelict, Is.Null, "The derelict was built with nobody near.");
            Assert.That(hunt.Pending, Has.Count.EqualTo(1));
            scene.Blueprints.TendHunts();
            Assert.That(scene.Hunt(ship), Is.SameAs(hunt), "A hunt whose derelict isn't built yet counts as over.");
            transforms.SetCoordinates(body, new EntityCoordinates(ship.Map, hunt.Position.Position + new System.Numerics.Vector2(300f, 0f)));
        });

        await WGBlueprintScene.RunUntil(pair, () => hunt.Derelict != null, "The derelict was never built.");
        await server.WaitAssertion(() =>
        {
            var ship = scene.Ships[0];
            Assert.That(hunt.Pending, Is.Empty);
            shard = hunt.Shards.Single();
            Assert.That(entMan.GetComponent<TransformComponent>(shard).GridUid, Is.EqualTo(hunt.Derelict), "The shard is not aboard.");
            scene.Blueprints.TendHunts();
            Assert.That(hunt.EndsAt, Is.Not.Null, "The crew is there and the search has not begun.");

            // Home with it.
            transforms.SetCoordinates(shard, ship.At(2.5f));
            transforms.SetCoordinates(body, ship.At(2.5f));
            scene.Blueprints.TendHunts();
            Assert.That(hunt.SiteReleased, Is.True);
            entMan.GetComponent<WGBlueprintDerelictComponent>(hunt.Encounter!.Value).Quiet = TimeSpan.FromHours(-1);
            scene.Blueprints.TendDerelicts();
        });

        await WGBlueprintScene.RunUntil(pair, () => entMan.Deleted(hunt.Derelict), "The derelict stayed.");
        await server.WaitAssertion(() =>
        {
            var ship = scene.Ships[0];
            scene.Blueprints.TendHunts();
            Assert.That(scene.Hunt(ship), Is.SameAs(hunt), "The hunt ended with its shard safe aboard.");

            var comp = entMan.GetComponent<WGBlueprintShardComponent>(shard);
            scene.Blueprints.Decode(ship.Console, (shard, comp), server.ProtoMan.Index(comp.Pattern!.Value), null);
            entMan.DeleteEntity(shard);
            scene.Blueprints.TendHunts();
            Assert.That(scene.Hunt(ship), Is.Null);
            Assert.That(scene.Points(ship), Is.EqualTo(600), "A hunt that succeeded was paid back.");

            scene.Cfg.SetCVar(EncountersCVars.Simulate, false);
            scene.Cfg.SetCVar(EncountersCVars.MaterializeInterval, EncountersCVars.MaterializeInterval.DefaultValue);
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>A derelict somebody destroys with the shards aboard pays nothing back; one the game removes does.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task OnlyTheGameTakingADerelictPaysBack(bool byTheGame)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1);
            var ship = scene.Ships[0];
            scene.Cfg.SetCVar(WGBlueprintCVars.SpaceSites, 1);
            scene.Cfg.SetCVar(WGBlueprintCVars.FeeRecovered, 400);
            server.System<ResearchSystem>().ModifyServerPoints(ship.Server, 1000 - scene.Points(ship));
            var hunt = scene.Locate(ship, [First, Second], inSpace: true);
            Assert.That(scene.Points(ship), Is.EqualTo(600));

            if (byTheGame)
                server.System<WGEncounterSystem>().End(hunt.Encounter!.Value);
            else
                entMan.DeleteEntity(hunt.Derelict!.Value);
            scene.Blueprints.TendHunts();
            Assert.That(scene.Hunt(ship), Is.Null, "A hunt outlived its derelict.");
            Assert.That(scene.Points(ship), Is.EqualTo(byTheGame ? 1000 : 600));
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>Shards sold on a pallet end the hunt and pay no fee back, also after the world they came from is gone.</summary>
    [Test]
    public async Task SoldShardsPayNothingBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var transforms = server.System<SharedTransformSystem>();
        WGBlueprintScene scene = default!;
        var console = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            scene.Cfg.SetCVar(WGBlueprintCVars.FeeRecovered, 5000);
            // Hunts stay on once this one's world is gone.
            scene.Cfg.SetCVar(WGBlueprintCVars.SpaceOnly, true);
            scene.Cfg.SetCVar(WGBlueprintCVars.SpaceSites, 1);
            server.System<ResearchSystem>().ModifyServerPoints(ship.Server, 5000 - scene.Points(ship));
            var hunt = scene.Locate(ship, [First, Second]);
            Assert.That(scene.Points(ship), Is.Zero);

            var pallet = entMan.SpawnAttachedTo("CargoPalletSell", ship.At(5.5f));
            var xform = entMan.GetComponent<TransformComponent>(pallet);
            if (!xform.Anchored)
                transforms.AnchorEntity((pallet, xform));
            console = entMan.SpawnAttachedTo("ComputerPalletConsole", ship.At(6.5f));
            foreach (var shard in hunt.Shards)
            {
                transforms.SetCoordinates(shard, ship.At(5.5f));
            }

            scene.Blueprints.TendHunts();
            Assert.That(hunt.SiteReleased, Is.True);
            entMan.DeleteEntity(scene.GroundMap);
        });
        // The pallet finds what lies on it by physics.
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var ship = scene.Ships[0];
            var shards = entMan.AllEntities<WGBlueprintShardComponent>().Select(ent => ent.Owner).ToList();
            entMan.EventBus.RaiseLocalEvent(console, new CargoPalletSellMessage());
            Assert.That(shards.All(uid => entMan.Deleted(uid) || entMan.IsQueuedForDeletion(uid)), Is.True, "The shards were not sold.");
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var ship = scene.Ships[0];
            scene.Blueprints.TendHunts();
            Assert.That(scene.Hunt(ship), Is.Null, "The hunt outlived its shards.");
            Assert.That(scene.Points(ship), Is.Zero, "Selling the shards paid the fee back.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>Once every shard has left the site the server is free again after a while, and the shards stay good; nothing is announced.</summary>
    [Test]
    public async Task ShardsKeptBackDontBlockTheServer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1);
            scene.AddSite(Site, DifficultyRating.Extreme);
            var ship = scene.Ships[0];
            var hunt = scene.Locate(ship, [Forgotten]);
            Assert.That(hunt.SignalAt, Is.Not.Null, "A Forgotten hunt is not announced.");
            var shard = hunt.Shards.Single();
            server.System<SharedTransformSystem>().SetCoordinates(shard, ship.At(2.5f));
            scene.Blueprints.TendHunts();
            Assert.That(hunt.SignalAt, Is.Null, "The sector is sent to an empty site.");
            Assert.That(scene.Hunt(ship), Is.SameAs(hunt));

            scene.Cfg.SetCVar(WGBlueprintCVars.ReturnMinutes, 0f);
            scene.Blueprints.TendHunts();
            Assert.That(scene.Hunt(ship), Is.Null, "A shard kept back blocks the server for the round.");
            Assert.That(entMan.Deleted(shard) || entMan.IsQueuedForDeletion(shard), Is.False, "A late hunt took a shard its crew had.");
            var comp = entMan.GetComponent<WGBlueprintShardComponent>(shard);
            var made = scene.Blueprints.Decode(ship.Console, (shard, comp), server.ProtoMan.Index(comp.Pattern!.Value), null);
            Assert.That(entMan.HasComponent<WGBlueprintConstructComponent>(made), Is.True);
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The state all clients get says that a hunt runs and for what, never where or whose. A viewer is told that alone: aboard
    /// the hunters' ship, or at a console with access set if they have the access, and the faction's too on its server.
    /// </summary>
    [Test]
    public async Task OnlyThoseWhoMayKnowAreToldThePlace()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            var stranger = scene.Somebody(ship, 2.5f);
            var captain = scene.Somebody(ship, 3.5f, "Captain");

            WGBlueprintLocatorState Shared()
            {
                scene.Blueprints.UpdateUi(ship.Console);
                Assert.That(server.System<SharedUserInterfaceSystem>().TryGetUiState<WGBlueprintLocatorState>(ship.Console.Owner, WGBlueprintLocatorUiKey.Key, out var state), Is.True);
                return state!;
            }

            WGBlueprintHuntState? Told(EntityUid viewer) => scene.Blueprints.ViewOf(ship.Console, viewer).Hunt;

            var hunt = scene.Locate(ship, [First]);
            var shared = Shared();
            var seen = shared.Hunt!;
            Assert.That(shared.HuntId, Is.EqualTo(hunt.Id));
            Assert.That(seen.ShowsPlace, Is.False);
            Assert.That(seen.Patterns, Is.EqualTo(new[] { First }));
            Assert.That(seen.Until, Is.GreaterThan(TimeSpan.Zero));
            Assert.That(seen.Site + seen.World + seen.Payer, Is.Empty, "Every client nearby is sent the site or the payer.");
            Assert.That(seen.Position, Is.EqualTo(Vector2i.Zero));
            Assert.That(seen.Area, Is.Null);

            Assert.That(Told(stranger)?.Site, Is.EqualTo(hunt.Site), "The hunters' own console hides the site.");
            Assert.That(Told(stranger)!.Area, Is.EqualTo(Site));
            Assert.That(scene.Blueprints.ViewOf(ship.Console, stranger).HuntId, Is.EqualTo(hunt.Id));

            // The same grid as a station: nobody's ship.
            entMan.RemoveComponent<Content.Shared._NF.Shipyard.Components.ShuttleDeedComponent>(ship.Grid.Owner);
            Assert.That(Told(stranger), Is.Null, "A console many share says where the hunt is.");

            scene.Restrict(ship.Console, "Captain");
            Assert.That(Told(stranger), Is.Null, "A console with access set tells somebody without it.");
            Assert.That(Told(captain)?.Site, Is.EqualTo(hunt.Site), "A console hides the site from those it is for.");
            Assert.That(scene.Blueprints.MayAbandon(stranger, ship.Console, hunt), Is.False);
            Assert.That(scene.Blueprints.MayAbandon(captain, ship.Console, hunt), Is.True);

            scene.Blueprints.Abandon(ship.Server);
            Assert.That(Shared().Outcome, Is.Not.Null.And.Not.Contains(hunt.Site), "Every client nearby is told where the last hunt went.");
            Assert.That(scene.Blueprints.ViewOf(ship.Console, stranger).Outcome, Is.Null);
            Assert.That(scene.Blueprints.ViewOf(ship.Console, captain).Outcome, Is.Not.Null);

            // On a faction's server the console's access is not enough, as whoever built it chose it.
            scene.GiveServer(ship, "ResearchAndDevelopmentServerTSFMC");
            var marine = scene.Somebody(ship, 5.5f, "Captain", "Tsfmc");
            hunt = scene.Locate(ship, [First]);
            Assert.That(Told(captain), Is.Null, "A console somebody built tells them where a faction hunts.");
            Assert.That(scene.Blueprints.MayAbandon(captain, ship.Console, hunt), Is.False);
            Assert.That(Told(marine)?.Site, Is.EqualTo(hunt.Site));
            Assert.That(scene.Blueprints.MayAbandon(marine, ship.Console, hunt), Is.True);
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>A small faction's crew meets half the guards on a world and half the squatters aboard a derelict; an ordinary crew all of them.</summary>
    [Test]
    public async Task ASmallFactionMeetsHalfTheGuards()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            Assert.That(WGBlueprintSystem.GuardScale(2, 0.5f), Is.EqualTo(WGBlueprintSystem.GuardScale(2, 1f) / 2));
            Assert.That(WGBlueprintSystem.GuardScale(3, 0.5f), Is.EqualTo(WGBlueprintSystem.GuardScale(3, 1f) / 2));

            scene = new WGBlueprintScene(pair, 2);
            scene.AddSite(new Box2i(0, 0, 24, 24), DifficultyRating.Hazardous);
            var ordinary = scene.Ships[0];
            var small = scene.Ships[1];
            // Nobody of the faction is online.
            scene.GiveServer(small, "ResearchAndDevelopmentServerTSFMC");
            scene.Cfg.SetCVar(WGBlueprintCVars.Guards, true);

            int Guards(WGBlueprintScene.Ship ship)
            {
                // The same rolls for both, so the smaller force is the first part of the larger.
                server.ResolveDependency<IRobustRandom>().SetSeed(525);
                var hunt = scene.Locate(ship, [Lost]);
                var count = hunt.Guards.Count;
                scene.Blueprints.Abandon(ship.Server);
                foreach (var guard in hunt.Guards)
                {
                    entMan.DeleteEntity(guard);
                }

                return count;
            }

            var few = Guards(small);
            var all = Guards(ordinary);
            Assert.That(few, Is.Positive);
            Assert.That(few, Is.LessThan(all), "A small faction meets as many guards as anybody.");

            // The hull's own people are deleted at the end of the tick, so both numbers can be read now.
            (int All, int Left) Squatters(WGBlueprintScene.Ship ship)
            {
                var hull = scene.Locate(ship, [Forgotten], inSpace: true).Derelict!.Value;
                var found = entMan.AllEntities<MobStateComponent>().Where(mob => entMan.GetComponent<TransformComponent>(mob.Owner).ParentUid == hull).ToList();
                return (found.Count, found.Count(mob => !entMan.IsQueuedForDeletion(mob.Owner)));
            }

            scene.Cfg.SetCVar(WGBlueprintCVars.SpaceSites, 2);
            var crowd = Squatters(ordinary);
            Assert.That(crowd.All, Is.GreaterThan(1), "Test setup: an empty derelict.");
            Assert.That(crowd.Left, Is.EqualTo(crowd.All));
            var thinned = Squatters(small);
            Assert.That(thinned.All, Is.GreaterThan(1));
            Assert.That(thinned.Left, Is.EqualTo((thinned.All + 1) / 2), "A small faction meets every squatter.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A derelict stays for anybody who would go with it, dead or away too: in a locker, in the cabin of a vehicle parked
    /// aboard, or turned into something else.
    /// </summary>
    [Test]
    public async Task NobodyIsLostWithADerelict()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1);
            scene.Cfg.SetCVar(WGBlueprintCVars.SpaceSites, 1);
            var hunt = scene.Locate(scene.Ships[0], [First], inSpace: true);
            var derelict = hunt.Derelict!.Value;
            var middle = new EntityCoordinates(derelict, entMan.GetComponent<MapGridComponent>(derelict).LocalAABB.Center);
            Assert.That(scene.Blueprints.InUse(derelict), Is.False, "An empty derelict never goes.");

            EntityUid Somebody(EntityCoordinates at)
            {
                var body = entMan.SpawnAttachedTo("MobHuman", at);
                entMan.EnsureComponent<BankAccountComponent>(body);
                return body;
            }

            var locker = entMan.SpawnAttachedTo("LockerSteel", middle);
            var hidden = Somebody(middle);
            Assert.That(server.System<EntityStorageSystem>().Insert(hidden, locker), Is.True, "Test setup: nobody fits in the locker.");
            Assert.That(scene.Blueprints.InUse(derelict), Is.True, "Somebody in a locker would go with the derelict.");
            entMan.DeleteEntity(hidden);
            Assert.That(scene.Blueprints.InUse(derelict), Is.False);

            var vehicle = entMan.SpawnAttachedTo("WGBlueprintTestVehicle", middle);
            Assert.That(server.System<VehicleInteriorSystem>().TryLoadInterior(vehicle, out var interior), Is.True, "Test setup: the cabin did not load.");
            Assert.That(scene.Blueprints.InUse(derelict), Is.False, "An empty vehicle keeps a derelict.");
            var passenger = Somebody(new EntityCoordinates(interior!.Grid, 1.5f, 1.5f));
            Assert.That(entMan.GetComponent<TransformComponent>(passenger).MapID, Is.Not.EqualTo(hunt.Position.MapId), "Test setup: the cabin is no map of its own.");
            Assert.That(scene.Blueprints.InUse(derelict), Is.True, "Somebody in a vehicle's cabin would go with the derelict.");
            entMan.DeleteEntity(passenger);
            entMan.DeleteEntity(vehicle);
            Assert.That(scene.Blueprints.InUse(derelict), Is.False);

            var turned = Somebody(middle);
            var shape = server.System<PolymorphSystem>().PolymorphEntity(turned, "Mouse");
            Assert.That(shape, Is.Not.Null);
            Assert.That(scene.Blueprints.InUse(derelict), Is.True, "Somebody turned into a mouse would never get their body back.");
            entMan.DeleteEntity(shape!.Value);
            entMan.DeleteEntity(turned);
            Assert.That(scene.Blueprints.InUse(derelict), Is.False);

            server.System<WGEncounterSystem>().End(hunt.Encounter!.Value);
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>A derelict stays while a player looks out of an eye aboard it, and while they sleep in a pod there. A ghost doesn't keep it.</summary>
    [Test]
    public async Task ADerelictStaysForAPlayerWhoseBodyIsElsewhere()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1);
            var ship = scene.Ships[0];
            scene.Cfg.SetCVar(WGBlueprintCVars.SpaceSites, 1);
            var hunt = scene.Locate(ship, [First], inSpace: true);
            var derelict = hunt.Derelict!.Value;
            var middle = new EntityCoordinates(derelict, entMan.GetComponent<MapGridComponent>(derelict).LocalAABB.Center);

            var minds = server.System<SharedMindSystem>();
            var body = entMan.SpawnAttachedTo("MobHuman", ship.At(2.5f));
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Quiet Sleeper").Owner, body);
            Assert.That(pair.Player.AttachedEntity, Is.EqualTo(body));
            Assert.That(scene.Blueprints.InUse(derelict), Is.False, "A player far away keeps a derelict.");

            // As an AI does through its eye, or a pilot through a remote helm.
            var eye = entMan.SpawnAttachedTo("Crowbar", middle);
            server.System<SharedEyeSystem>().SetTarget(body, eye);
            Assert.That(scene.Blueprints.InUse(derelict), Is.True, "The derelict goes from under a player's eye.");
            server.System<SharedEyeSystem>().SetTarget(body, null);
            Assert.That(scene.Blueprints.InUse(derelict), Is.False);

            var pod = entMan.SpawnAttachedTo("MachineCryoSleepPod", middle);
            var cryo = server.System<CryoSleepSystem>();
            Assert.That(cryo.InsertBody(body, entMan.GetComponent<CryoSleepComponent>(pod), false), Is.True);
            cryo.CryoStoreBody(body, pod);
            Assert.That(entMan.GetComponent<TransformComponent>(body).GridUid, Is.Not.EqualTo(derelict), "Test setup: the body was not put away.");
            Assert.That(scene.Blueprints.InUse(derelict), Is.True, "Somebody asleep would lose the pod they wake in.");
            entMan.DeleteEntity(body);
            Assert.That(scene.Blueprints.InUse(derelict), Is.False, "A ghost keeps a derelict.");

            server.System<WGEncounterSystem>().End(hunt.Encounter!.Value);
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A world that goes in the seconds after shards were carried off it pays back only what went with it, whether a carried
    /// one still exists or was used up since.
    /// </summary>
    [Test]
    public async Task AShardTakenJustBeforeItsWorldGoesIsNotPaidBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var transforms = server.System<SharedTransformSystem>();
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            scene.Cfg.SetCVar(WGBlueprintCVars.FeeRecovered, 400);
            server.System<ResearchSystem>().ModifyServerPoints(ship.Server, 1000 - scene.Points(ship));
            var hunt = scene.Locate(ship, [First, Second, Third, Fourth]);
            scene.Blueprints.TendHunts();
            var shards = hunt.Shards.ToList();

            // Nobody looks at the hunt between these.
            transforms.SetCoordinates(shards[0], ship.At(2.5f));
            transforms.SetCoordinates(shards[1], ship.At(3.5f));
            entMan.DeleteEntity(scene.GroundMap);
            entMan.DeleteEntity(shards[1]);
            scene.Blueprints.TendHunts();

            Assert.That(scene.Hunt(ship), Is.Null, "A hunt outlived its world.");
            Assert.That(scene.Points(ship), Is.EqualTo(800), "Two of four shards went with the world, so half of the fee comes back.");
            Assert.That(entMan.Deleted(shards[0]) || entMan.IsQueuedForDeletion(shards[0]), Is.False, "A shard its crew had was taken from them.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>A refund follows its character through a rename, during the hunt and after, stays owed while the bank refuses it, and is paid once.</summary>
    [Test]
    public async Task ARefundFollowsItsCharacterAndIsPaidOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var bank = server.System<BankSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var session = pair.Player!;
        var saves = new List<Task>();
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1);
            scene.AddSite(Site, DifficultyRating.Hazardous);
            var ship = scene.Ships[0];
            scene.Cfg.SetCVar(WGBlueprintCVars.PointsShare, 0.5f);
            scene.Cfg.SetCVar(WGBlueprintCVars.FeeLost, 400);
            var payer = entMan.SpawnAttachedTo("MobHuman", ship.At(2.5f));
            entMan.EnsureComponent<BankAccountComponent>(payer);
            server.PlayerMan.SetAttachedEntity(session, payer);
            var slot = prefs.GetPreferences(session.UserId).SelectedCharacterIndex;

            HumanoidCharacterProfile Character() => (HumanoidCharacterProfile) prefs.GetPreferences(session.UserId).Characters[slot];

            void Rename(string name)
            {
                saves.Add(prefs.SetProfile(session.UserId, slot, Character().WithName(name)));
                Assert.That(Character().Name, Is.EqualTo(name), "Test setup: the character was not renamed.");
            }

            Assert.That(bank.TryBankDeposit(session, prefs.GetPreferences(session.UserId), Character(), 1000, out _), Is.True);
            server.System<ResearchSystem>().ModifyServerPoints(ship.Server, 1000 - scene.Points(ship));
            Assert.That(scene.Locate(ship, [Lost], payer).FromBank, Is.EqualTo(200));
            Rename("Mara Quill");

            // An account with no room for a thaler more.
            Assert.That(bank.TryBankDeposit(session, prefs.GetPreferences(session.UserId), Character(), int.MaxValue - Character().BankBalance, out _), Is.True);
            entMan.DeleteEntity(scene.GroundMap);
            scene.Blueprints.TendHunts();
            Assert.That(scene.Hunt(ship), Is.Null);
            Assert.That(Character().BankBalance, Is.EqualTo(int.MaxValue));
            Rename("Mara Fenn");

            Assert.That(bank.TryBankWithdraw(session, prefs.GetPreferences(session.UserId), Character(), 500, out _), Is.True);
            scene.Blueprints.PayRefunds();
            Assert.That(Character().BankBalance, Is.EqualTo(int.MaxValue - 300), "A refund the bank once refused, to a renamed character, is lost.");
            scene.Blueprints.PayRefunds();
            Assert.That(Character().BankBalance, Is.EqualTo(int.MaxValue - 300), "A refund was paid twice.");
            server.PlayerMan.SetAttachedEntity(session, null);
        });

        await Task.WhenAll(saves);
        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>A refund that is still owed goes with its character: a namesake made in the same slot later doesn't get it.</summary>
    [Test]
    public async Task ADeletedCharactersRefundGoesWithIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var clientPrefs = pair.Client.ResolveDependency<IClientPreferencesManager>();
        var session = pair.Player!;
        var user = session.UserId;
        const string name = "Mara Quill";
        var saves = new List<Task>();
        var paid = prefs.GetPreferences(user).SelectedCharacterIndex + 1;
        WGBlueprintScene scene = default!;

        HumanoidCharacterProfile Character(int slot) => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[slot];

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1);
            scene.AddSite(Site, DifficultyRating.Hazardous);
            var ship = scene.Ships[0];
            scene.Cfg.SetCVar(WGBlueprintCVars.PointsShare, 0.5f);
            scene.Cfg.SetCVar(WGBlueprintCVars.FeeLost, 400);
            var payer = entMan.SpawnAttachedTo("MobHuman", ship.At(2.5f));
            entMan.EnsureComponent<BankAccountComponent>(payer);
            server.PlayerMan.SetAttachedEntity(session, payer);
            Assert.That(server.System<BankSystem>().TryBankDeposit(session, prefs.GetPreferences(user), Character(paid - 1), 1000, out _), Is.True);
            server.System<ResearchSystem>().ModifyServerPoints(ship.Server, 1000 - scene.Points(ship));

            // As if the player had paid as another character and changed since, one whose account has no room.
            saves.Add(prefs.SetProfile(user, paid, Character(paid - 1).WithName(name).WithBankBalance(int.MaxValue)));
            scene.Locate(ship, [Lost], payer).PayerCharacter = (paid, new HashSet<string> { name });
            entMan.DeleteEntity(scene.GroundMap);
            scene.Blueprints.TendHunts();
            Assert.That(scene.Blueprints.OwedRefunds, Is.EqualTo(1), "Test setup: the bank took the refund.");
            server.PlayerMan.SetAttachedEntity(session, null);
            prefs.ResendPreferences(user);
        });
        await Task.WhenAll(saves);

        for (var tick = 0; tick < 300 && clientPrefs.Preferences?.Characters.ContainsKey(paid) != true; tick++)
        {
            await pair.RunTicksSync(1);
        }

        await pair.Client.WaitPost(() => clientPrefs.DeleteCharacter(paid));
        await WGBlueprintScene.RunUntil(pair, () => scene.Blueprints.OwedRefunds == 0, "A deleted character is still owed a refund.");
        await server.WaitAssertion(() =>
        {
            Assert.That(prefs.GetPreferences(user).Characters.ContainsKey(paid), Is.False);
            saves.Add(prefs.SetProfile(user, paid, Character(paid - 1).WithName(name).WithBankBalance(500)));
            scene.Blueprints.PayRefunds();
            Assert.That(Character(paid).BankBalance, Is.EqualTo(500), "A namesake got a deleted character's refund.");
        });

        await Task.WhenAll(saves);
        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>The wait after a hunt shows on the open consoles of every server aboard, also when the hunt's own server is taken apart.</summary>
    [Test]
    public async Task EveryServerAboardShowsTheWait()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            var ui = server.System<SharedUserInterfaceSystem>();
            var other = scene.AddConsole(ship, 2.5f);
            var second = entMan.SpawnAttachedTo("ResearchAndDevelopmentServer", ship.At(3.5f));
            server.System<ResearchSystem>().RegisterClient(other, second);
            var user = entMan.SpawnAttachedTo("MobHuman", ship.At(2.5f));

            bool Waits()
            {
                Assert.That(ui.TryGetUiState<WGBlueprintLocatorState>(other.Owner, WGBlueprintLocatorUiKey.Key, out var state), Is.True);
                return state!.NextHunt > server.Timing.CurTime;
            }

            scene.Locate(ship, [First]);
            Assert.That(ui.TryOpenUi(other.Owner, WGBlueprintLocatorUiKey.Key, user), Is.True);
            Assert.That(Waits(), Is.False);
            scene.Cfg.SetCVar(WGBlueprintCVars.WaitMinutes, 5f);
            scene.Blueprints.Abandon(ship.Server);
            Assert.That(Waits(), Is.True, "Another server's console still says Ready.");

            // Shortened, it is over at once; lengthened, the same wait goes on.
            scene.Cfg.SetCVar(WGBlueprintCVars.WaitMinutes, 0f);
            Assert.That(Waits(), Is.False, "A wait that has begun ignores the setting.");
            scene.Cfg.SetCVar(WGBlueprintCVars.WaitMinutes, 5f);
            Assert.That(Waits(), Is.True);

            scene.State(ship.Server).WaitFrom = null;
            entMan.GetComponent<WGBlueprintGridComponent>(ship.Grid.Owner).WaitFrom = null;
            scene.Blueprints.UpdateUi(other);
            Assert.That(Waits(), Is.False);
            scene.Locate(ship, [First]);
            entMan.DeleteEntity(ship.Server);
            Assert.That(Waits(), Is.True, "Taking the server apart spares the ship the wait.");
            ship.Server = second;
            ship.Console = other;
            Assert.That(scene.Refused(ship, First), Is.EqualTo("wg-blueprint-locator-cooldown"));
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>A console that is open shows an array that starts to work, and one that is taken off the server, without being asked.</summary>
    [Test]
    public async Task AnOpenConsoleCountsItsArraysAnew()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ui = server.System<SharedUserInterfaceSystem>();
        var research = server.System<ResearchSystem>();
        WGBlueprintScene scene = default!;
        var array = EntityUid.Invalid;

        int Shown()
        {
            return ui.TryGetUiState<WGBlueprintLocatorState>(scene.Ships[0].Console.Owner, WGBlueprintLocatorUiKey.Key, out var state) ? state.Arrays : -1;
        }

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            var user = entMan.SpawnAttachedTo("MobHuman", ship.At(2.5f));
            Assert.That(ui.TryOpenUi(ship.Console.Owner, WGBlueprintLocatorUiKey.Key, user), Is.True);
            Assert.That(Shown(), Is.Zero);
            array = entMan.SpawnAttachedTo("WGDecodingArray", ship.At(4.5f));
            // Without a receiver it counts as powered.
            entMan.RemoveComponent<ApcPowerReceiverComponent>(array);
            research.RegisterClient(array, ship.Server);
        });

        await WGBlueprintScene.RunUntil(pair, () => Shown() == 1, "An open console doesn't show a new array.");
        await server.WaitPost(() => research.UnregisterClient(array));
        await WGBlueprintScene.RunUntil(pair, () => Shown() == 0, "An open console still shows an array that is gone.");

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }
}
