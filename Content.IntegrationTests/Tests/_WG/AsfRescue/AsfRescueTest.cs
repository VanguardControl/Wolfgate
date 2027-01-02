#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using Content.IntegrationTests.Tests._WG.Contracts;
using Content.Server._WG.AsfRescue;
using Content.Server._WG.Contracts;
using Content.Server._WG.ShipPa;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._Mono.Company;
using Content.Shared._WG.AsfRescue;
using Content.Shared.Atmos;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind;
using Content.Shared.Stacks;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.AsfRescue;

/// <summary>
/// The distress calls the ASF answers: a dead helm can still send one, a stranded ship put right with an ASF member
/// there pays once, somebody brought home pays once, and a call without trouble or from beside a station pays nothing.
/// </summary>
[TestFixture]
[TestOf(typeof(WGAsfRescueSystem))]
public sealed class AsfRescueTest
{
    private const string Generator = "PortableGeneratorPacman";

    /// <summary>Standing is saved under a character's name and a reused server keeps it, so every rescuer is somebody new.</summary>
    private static int _rescuers;

    private sealed class Scene
    {
        public required RobustIntegrationTest.ServerIntegrationInstance Server;
        public EntityUid Lantern, Ship, Helm, Stranded, Rescuer;
        public IEntityManager Ent => Server.EntMan;
        public WGAsfRescueSystem Rescue => Ent.System<WGAsfRescueSystem>();
        public ShipAlertSystem Alerts => Ent.System<ShipAlertSystem>();
        public SharedTransformSystem Transform => Ent.System<SharedTransformSystem>();

        public WGDistressCall Call() => Rescue.Calls(Lantern).Single();

        /// <summary>The helm's power, which stands for the ship's own.</summary>
        public void Power(bool on)
        {
            var power = Ent.GetComponent<ApcPowerReceiverComponent>(Helm);
            power.NeedsPower = !on;
        }

        public void Engines(bool on) => Ent.GetComponent<ShuttleComponent>(Ship).LinearThrust[2] = on ? 100f : 0f;
    }

    /// <summary>A Lantern Post, a ship with somebody aboard, and an ASF member who is not on it.</summary>
    private static async Task<Scene> Build(Pair.TestPair pair, Vector2 at)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var scene = new Scene { Server = server };
        var session = await server.AddDummySession("WGRescuer");
        await server.WaitPost(() =>
        {
            var ent = server.EntMan;
            // Air everywhere, so an open hull is none of the trouble.
            ent.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, new GasMixture(Air(), Atmospherics.T20C));
            ContractFlowTest.Station(server, map, new Vector2(0f, 3000f), "Frontier");
            var station = ContractFlowTest.Station(server, map, Vector2.Zero, "WGAsfLantern");
            scene.Lantern = ContractFlowTest.Largest(server, station);
            var maps = ent.System<SharedMapSystem>();
            var ship = maps.CreateGridEntity(map.MapId);
            for (var x = 0; x < 8; x++)
            for (var y = 0; y < 8; y++)
                maps.SetTile(ship.Owner, ship.Comp, new Vector2i(x, y), map.Tile.Tile);
            scene.Transform.SetLocalPosition(ship.Owner, at);
            ent.EnsureComponent<ShuttleComponent>(ship.Owner);
            scene.Ship = ship.Owner;
            scene.Helm = ent.SpawnAttachedTo("ComputerShuttle", new EntityCoordinates(ship.Owner, 4.5f, 6.5f));

            var minds = ent.System<SharedMindSystem>();
            EntityUid Somebody(ICommonSession player, EntityUid grid, string name)
            {
                var body = ent.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 2.5f, 2.5f));
                minds.TransferTo(minds.CreateMind(player.UserId, name).Owner, body);
                // Nobody here breathes; only what a test does should hurt them.
                ent.System<SharedGodmodeSystem>().EnableGodmode(body);
                return body;
            }

            scene.Stranded = Somebody(pair.Player!, ship.Owner, "Test Castaway");
            scene.Rescuer = Somebody(session, scene.Lantern, $"Test Rescuer {Interlocked.Increment(ref _rescuers)}");
            var company = ent.EnsureComponent<CompanyComponent>(scene.Rescuer);
            company.CompanyName = "WGAsf";
            ent.Dirty(scene.Rescuer, company);
            scene.Power(true);
            scene.Engines(true);
        });
        await PoolManager.WaitUntil(server, () => scene.Ent.GetComponent<ApcPowerReceiverComponent>(scene.Helm).Powered
            && scene.Ent.GetComponent<GridAtmosphereComponent>(scene.Ship).Tiles.Count >= 64);
        await server.WaitPost(() =>
        {
            foreach (var mix in scene.Ent.System<AtmosphereSystem>().GetAllMixtures(scene.Ship))
            {
                if (!mix.Immutable)
                    mix.CopyFrom(new GasMixture(Air(), Atmospherics.T20C) { Volume = mix.Volume });
            }
        });
        return scene;
    }

    private static float[] Air()
    {
        var gases = new float[Atmospherics.AdjustedNumberOfGases];
        gases[(int) Gas.Oxygen] = 21.8f;
        gases[(int) Gas.Nitrogen] = 82.1f;
        return gases;
    }

    private static PoolSettings Settings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task StrandedShipPutRightPaysOnce()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var scene = await Build(pair, new Vector2(9000f, 0f));
        var server = pair.Server;
        await server.WaitPost(() => scene.Power(false));
        await PoolManager.WaitUntil(server, () => !scene.Ent.GetComponent<ApcPowerReceiverComponent>(scene.Helm).Powered);

        await server.WaitAssertion(() =>
        {
            // A dead helm has no screen; its battery sends the call.
            var ev = new GetVerbsEvent<Verb>(scene.Stranded, scene.Helm, null, null, true, true, true, new List<VerbCategory>());
            scene.Ent.EventBus.RaiseLocalEvent(scene.Helm, ev);
            var text = Robust.Shared.Localization.Loc.GetString("ship-distress-battery-send");
            var send = ev.Verbs.SingleOrDefault(v => v.Text == text);
            Assert.That(send, Is.Not.Null, "A helm without power offers no SOS.");
            scene.Engines(false);
            send!.Act!();
            var call = scene.Call();
            Assert.That(call.Automated, Is.False);
            Assert.That(call.Trouble & (WGShipTrouble.Power | WGShipTrouble.Engines), Is.EqualTo(WGShipTrouble.Power | WGShipTrouble.Engines));
            Assert.That(call.Distance, Is.EqualTo(9f).Within(0.2f));

            Assert.That(scene.Rescue.Answer(call.Ship, "Porter", scene.Rescuer), Is.True);
            Assert.That(scene.Call().Answering, Is.EqualTo("Porter"));
            scene.Transform.SetCoordinates(scene.Rescuer, new EntityCoordinates(scene.Ship, 3.5f, 3.5f));
        });

        // Half the trouble gone is not enough.
        await server.WaitPost(() => scene.Power(true));
        await pair.RunSeconds(35);
        await server.WaitAssertion(() =>
        {
            Assert.That(scene.Rescue.Owed(scene.Rescuer), Is.Zero, "A ship that can't fly was paid for.");
            scene.Engines(true);
        });
        await pair.RunSeconds(6);
        await server.WaitAssertion(() => Assert.That(scene.Call().Trouble, Is.EqualTo(WGShipTrouble.None)));
        await PoolManager.WaitUntil(server, () => scene.Rescue.Owed(scene.Rescuer) > 0, 3000);

        await server.WaitAssertion(() =>
        {
            Assert.That(scene.Rescue.Owed(scene.Rescuer), Is.EqualTo(WGAsfRescueSystem.ShipGrants));
            Assert.That(scene.Rescue.Owed(scene.Stranded), Is.Zero);
            var contracts = scene.Ent.System<WGContractSystem>();
            Assert.That(contracts.Standing(contracts.HolderOf(scene.Rescuer)!.Value, "WGContractorAsfResearch"),
                Is.EqualTo(WGAsfRescueSystem.Standing));

            Assert.That(scene.Rescue.Collect(scene.Rescuer), Is.EqualTo(WGAsfRescueSystem.ShipGrants));
            Assert.That(scene.Rescue.Collect(scene.Rescuer), Is.Zero, "The same grants were handed out twice.");
            var held = 0;
            var stacks = scene.Ent.EntityQueryEnumerator<StackComponent, TransformComponent>();
            while (stacks.MoveNext(out _, out var stack, out var xform))
            {
                if (stack.StackTypeId == "WGAsfRewardGrant" && (xform.ParentUid == scene.Rescuer || xform.GridUid == scene.Ship))
                    held += stack.Count;
            }
            Assert.That(held, Is.EqualTo(WGAsfRescueSystem.ShipGrants), "The grants never reached the rescuer.");

            // The same people in the same trouble again.
            scene.Engines(false);
        });
        await pair.RunSeconds(6);
        await server.WaitPost(() => scene.Engines(true));
        await pair.RunSeconds(35);
        await server.WaitAssertion(() =>
            Assert.That(scene.Rescue.Owed(scene.Rescuer), Is.Zero, "The same people paid for a second breakdown."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LiftWithoutTroublePaysNothing()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var scene = await Build(pair, new Vector2(9000f, 0f));
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            // Nothing is wrong with the ship: bringing somebody home from it is a lift, not a rescue.
            scene.Alerts.SetDistress(scene.Ship, true);
            Assert.That(scene.Call().Trouble, Is.EqualTo(WGShipTrouble.None));
            scene.Transform.SetCoordinates(scene.Stranded, new EntityCoordinates(scene.Lantern, 2.5f, 3.5f));
        });
        await pair.RunSeconds(12);
        await server.WaitAssertion(() =>
        {
            Assert.That(scene.Rescue.Owed(scene.Rescuer), Is.Zero, "A call without trouble was paid for.");
            scene.Alerts.SetDistress(scene.Ship, false);
            Assert.That(scene.Rescue.Calls(scene.Lantern), Is.Empty);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PersonBroughtHomePaysOnce()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var scene = await Build(pair, new Vector2(9000f, 0f));
        var server = pair.Server;
        await server.WaitPost(() =>
        {
            scene.Engines(false);
            scene.Alerts.SetDistress(scene.Ship, true);
            scene.Transform.SetCoordinates(scene.Stranded, new EntityCoordinates(scene.Lantern, 2.5f, 3.5f));
        });
        await PoolManager.WaitUntil(server, () => scene.Rescue.Owed(scene.Rescuer) > 0, 1500);
        await server.WaitAssertion(() =>
        {
            Assert.That(scene.Rescue.Owed(scene.Rescuer), Is.EqualTo(WGAsfRescueSystem.PersonGrants));
            // Out and back again: the same person pays once a round.
            scene.Transform.SetCoordinates(scene.Stranded, new EntityCoordinates(scene.Ship, 2.5f, 2.5f));
            scene.Alerts.SetDistress(scene.Ship, false);
            scene.Alerts.SetDistress(scene.Ship, true);
        });
        await pair.RunSeconds(6);
        await server.WaitPost(() => scene.Transform.SetCoordinates(scene.Stranded, new EntityCoordinates(scene.Lantern, 2.5f, 3.5f)));
        await pair.RunSeconds(12);
        await server.WaitAssertion(() =>
            Assert.That(scene.Rescue.Owed(scene.Rescuer), Is.EqualTo(WGAsfRescueSystem.PersonGrants), "The same person paid twice."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CallBesideAStationPaysNothing()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var scene = await Build(pair, new Vector2(100f, 0f));
        var server = pair.Server;
        await server.WaitPost(() =>
        {
            scene.Engines(false);
            scene.Alerts.SetDistress(scene.Ship, true);
            scene.Transform.SetCoordinates(scene.Stranded, new EntityCoordinates(scene.Lantern, 2.5f, 3.5f));
        });
        await pair.RunSeconds(12);
        await server.WaitAssertion(() =>
            Assert.That(scene.Rescue.Owed(scene.Rescuer), Is.Zero, "A call from beside the post was paid for."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EmptyGeneratorReadsAsOutOfFuel()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var scene = await Build(pair, new Vector2(9000f, 0f));
        var server = pair.Server;
        EntityUid generator = default;
        await server.WaitAssertion(() =>
        {
            generator = scene.Ent.SpawnAttachedTo(Generator, new EntityCoordinates(scene.Ship, 6.5f, 2.5f));
            scene.Transform.AnchorEntity(generator);
            var materials = scene.Ent.System<Content.Server.Materials.MaterialStorageSystem>();
            var fuel = scene.Ent.GetComponent<Content.Server.Power.Generator.SolidFuelGeneratorAdapterComponent>(generator).FuelMaterial;
            materials.TrySetMaterialAmount(generator, fuel, 0);
            scene.Alerts.SetDistress(scene.Ship, true);
            Assert.That(scene.Call().Trouble, Is.EqualTo(WGShipTrouble.Fuel));

            scene.Transform.SetCoordinates(scene.Rescuer, new EntityCoordinates(scene.Ship, 3.5f, 3.5f));
            var limit = scene.Ent.GetComponent<Content.Shared.Materials.MaterialStorageComponent>(generator).StorageLimit!.Value;
            materials.TrySetMaterialAmount(generator, fuel, limit / 2);
        });
        await PoolManager.WaitUntil(server, () => scene.Rescue.Owed(scene.Rescuer) > 0, 3000);
        await server.WaitAssertion(() =>
            Assert.That(scene.Rescue.Owed(scene.Rescuer), Is.EqualTo(WGAsfRescueSystem.ShipGrants), "Refuelling was not paid for."));
        await pair.CleanReturnAsync();
    }
}
