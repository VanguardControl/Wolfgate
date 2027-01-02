using System.Linq;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Perception;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared._WG.Psionics.Undertow;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>What an Esper feels in machinery outside the lab: any of it, from the power it is passing.</summary>
[TestFixture]
[TestOf(typeof(WGFieldSignatureSystem))]
public sealed class WGFieldSignatureTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGSignatureTestLoad
  components:
  - type: Transform
    anchored: true
  - type: ApcPowerReceiver
    needsPower: false
    powerLoad: 50
";

    [Test]
    public async Task EveryKindOfMachineReadsFromItsPower()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var signature = server.System<WGFieldSignatureSystem>();
        EntityUid supplier = default, consumer = default, store = default, lamp = default;
        await server.WaitAssertion(() =>
        {
            var at = map.GridCoords;
            for (var x = 1; x <= 3; x++)
                server.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            supplier = em.SpawnAttachedTo("DebugGenerator", at);
            em.SpawnAttachedTo("CableHV", at);
            consumer = em.SpawnAttachedTo("DebugConsumer", at);
            em.GetComponent<PowerConsumerComponent>(consumer).DrawRate = 20_000f;
            store = em.SpawnAttachedTo("SMESBasic", new EntityCoordinates(map.Grid, 3.5f, 0.5f));

            lamp = em.SpawnAttachedTo("WGSignatureTestLoad", at);
            var tray = em.SpawnAttachedTo("hydroponicsTray", at);
            Assert.That(signature.Strength(tray), Is.EqualTo(1), "A machine off the net is still a machine.");
            Assert.That(signature.Strength(em.SpawnAttachedTo("BlastDoorOpen", at)), Is.EqualTo(1), "Nor one that is only signalled.");
            Assert.That(signature.Strength(em.SpawnAttachedTo("WGEsperLabTerminal", at)), Is.EqualTo(1));
            var wall = em.SpawnAttachedTo("Table", at);
            Assert.That(signature.Supply(wall, out _), Is.EqualTo(WGFieldSupply.None));
            signature.SetSource(wall, 250f);
            Assert.That(signature.Strength(wall), Is.EqualTo(2));
            signature.SetSource(wall, 0f);
            Assert.That(signature.Strength(wall), Is.Zero);
        });
        await pair.RunTicksSync(5 * server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(signature.Strength(consumer), Is.EqualTo(4), "A machine wired straight to the mains reads nothing.");
            Assert.That(signature.Strength(supplier), Is.GreaterThanOrEqualTo(4), "A generator reads nothing.");
            server.System<BatterySystem>().SetCharge(store, 0f);
            Assert.That(signature.Supply(store, out _), Is.EqualTo(WGFieldSupply.Dead), "An empty battery should feel dead.");
            server.System<BatterySystem>().SetCharge(store, 1_000f);
            Assert.That(signature.Strength(store), Is.EqualTo(1), "A charged battery reads nothing.");
            em.GetComponent<PowerSupplierComponent>(supplier).Enabled = false;
            Assert.That(signature.Strength(supplier), Is.Zero);

            Assert.That(signature.Strength(lamp), Is.EqualTo(1));
            em.GetComponent<ApcPowerReceiverComponent>(lamp).Load = 5_000f;
            Assert.That(signature.Strength(lamp), Is.EqualTo(3), "It doesn't follow what the machine draws.");
            server.System<PowerReceiverSystem>().SetNeedsPower(lamp, true);
        });
        await pair.RunTicksSync(server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(signature.Supply(lamp, out _), Is.EqualTo(WGFieldSupply.Dead), "A dead machine should feel dead.");
            Assert.That(signature.Strength(lamp), Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheStrongestIsFeltInACrowd()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        EntityUid user = default, big = default, coil = default;
        await server.WaitPost(() =>
        {
            for (var x = -1; x <= 6; x++)
                server.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            EntityCoordinates At(int x) => new(map.Grid, x + 0.5f, 0.5f);
            user = em.SpawnAttachedTo("MobHuman", At(0));
            for (var i = 0; i < WGPerception.ContactLimit + 4; i++)
                em.SpawnAttachedTo("WGSignatureTestLoad", At(1));
            coil = em.SpawnAttachedTo("WGFieldCalibrationCoil", At(3));
            server.System<PowerReceiverSystem>().SetNeedsPower(coil, false);
            big = em.SpawnAttachedTo("WGSignatureTestLoad", At(5));
            em.GetComponent<ApcPowerReceiverComponent>(big).Load = 400_000f;
        });
        await pair.RunTicksSync(server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            server.System<WGPsionicsSystem>().MakePsion(user, 3, "WGPsionicKinesis", "WGPsionicEcho");
            server.System<WGPsionicUndertowSystem>().ToggleLook(user);
            var sample = server.System<WGFieldPerceptionSystem>().Read(user, map.MapUid,
                server.System<SharedTransformSystem>().GetMapCoordinates(user), em.GetComponent<WGPsionicLookingComponent>(user));
            Assert.That(sample, Is.Not.Null);
            Assert.That(sample!.Contacts, Has.Count.EqualTo(WGPerception.ContactLimit));
            Assert.That(sample.Contacts[0].Target, Is.EqualTo(em.GetNetEntity(coil)), "The coil an Esper is asked to find was crowded out.");
            Assert.That(sample.Contacts[1].Target, Is.EqualTo(em.GetNetEntity(big)), "Lamps hid the reactor.");
            Assert.That(sample.Contacts[1].Strength, Is.EqualTo(5));
            Assert.That(server.System<WGFieldPerceptionSystem>().Diagnose(user, big), "Resonance can't read a machine with no break point.");
            Assert.That(sample.Contacts.All(c => (c.Bands & WGFieldBand.Power) != 0 && c.Strength > 0));
        });
        await pair.CleanReturnAsync();
    }
}
