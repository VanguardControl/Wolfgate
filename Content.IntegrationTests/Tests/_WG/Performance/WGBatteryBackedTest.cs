#nullable enable
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Power.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>A machine with a battery of its own runs on it off the grid, and stops once the battery part is gone.</summary>
[TestFixture]
[TestOf(typeof(PowerNetSystem))]
public sealed class WGBatteryBackedTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGBatteryBackedMachine
  components:
  - type: Battery
    maxCharge: 100000
    startingCharge: 100000
  - type: ApcPowerReceiver
    powerLoad: 5
  - type: ApcPowerReceiverBattery
";

    [Test]
    public async Task RunsOnItsOwnBattery()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        ApcPowerReceiverComponent receiver = default!;
        var machine = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            machine = entMan.SpawnAttachedTo("WGBatteryBackedMachine", map.GridCoords);
            receiver = entMan.GetComponent<ApcPowerReceiverComponent>(machine);
        });

        // The power update comes twice a second.
        for (var tick = 0; tick < 90 && !receiver.Powered; tick++)
            await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(receiver.Powered, "A machine with a full battery didn't run on it.");
            Assert.That(entMan.GetComponent<ApcPowerReceiverBatteryComponent>(machine).Enabled, "It ran, but not on its battery.");
            entMan.RemoveComponent<ApcPowerReceiverBatteryComponent>(machine);
        });

        for (var tick = 0; tick < 90 && receiver.Powered; tick++)
            await server.WaitRunTicks(1);

        await server.WaitAssertion(() => Assert.That(receiver.Powered, Is.False, "It went on running without its battery part."));
        await pair.CleanReturnAsync();
    }
}
