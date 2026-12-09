#nullable enable
using Content.Server._Mono.NPC.HTN.Operators;
using Content.Server.NPC;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Shuttles;

/// <summary>
/// #1887: every helm shares one autopilot operator, so its "arrival already announced" flag let one ship's stop silence
/// another ship's arrival cue. The flag is kept per ship now.
/// </summary>
[TestFixture]
[TestOf(typeof(ShipMoveToOperator))]
public sealed class AutopilotDoneFlagTest
{
    private const string DoneKey = "WgShipSteeringDoneRaised";

    [Test]
    public async Task EachShipAnnouncesItsOwnArrival()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var op = new ShipMoveToOperator();
            op.Initialize(server.EntMan.EntitySysManager);

            var first = new NPCBlackboard();
            first.SetValue(NPCBlackboard.Owner, server.EntMan.SpawnEntity(null, new MapCoordinates(0, 0, map.MapId)));
            var second = new NPCBlackboard();
            second.SetValue(NPCBlackboard.Owner, server.EntMan.SpawnEntity(null, new MapCoordinates(5, 0, map.MapId)));

            op.Startup(first);
            op.Startup(second);
            op.ConditionalShutdown(second);

            Assert.Multiple(() =>
            {
                Assert.That(second.TryGetValue<bool>(DoneKey, out var secondDone, server.EntMan) && secondDone, Is.True,
                    "The ship that stopped did not announce it.");
                Assert.That(first.TryGetValue<bool>(DoneKey, out var firstDone, server.EntMan) && !firstDone, Is.True,
                    "Another ship's stop counted as this ship's arrival.");
            });

            op.ConditionalShutdown(first);
            Assert.That(first.TryGetValue<bool>(DoneKey, out var done, server.EntMan) && done, Is.True,
                "The first ship's arrival was silenced by the second's.");
        });

        await pair.CleanReturnAsync();
    }
}
