#nullable enable
using Content.Shared.Gravity;
using Content.Shared.Slippery;
using Content.Shared.StepTrigger.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>A mob deleted while it stands on something slippery isn't slipped as its contacts end.</summary>
[TestFixture]
[TestOf(typeof(SlipperySystem))]
public sealed class WGSlipDeletedMobTest
{
#pragma warning disable RA0002 // Sets up and reads the soap's step trigger.
    [Test]
    public async Task DeletedMobDoesNotSlipTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mob = default;
        StepTriggerComponent trigger = default!;

        await server.WaitPost(() =>
        {
            var gravity = entMan.EnsureComponent<GravityComponent>(map.Grid.Owner);
            gravity.Enabled = true;
            gravity.Inherent = true;

            var soap = entMan.SpawnAttachedTo("Soap", map.GridCoords);
            trigger = entMan.GetComponent<StepTriggerComponent>(soap);
            trigger.StepOn = true; // Slips whoever steps off it, not on.
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });

        for (var i = 0; i < 60 && !trigger.Colliding.Contains(mob); i++)
        {
            await server.WaitRunTicks(1);
        }

        // An error logged by the deletion fails the test.
        await server.WaitAssertion(() =>
        {
            Assert.That(trigger.Colliding, Does.Contain(mob), "Precondition: the mob stands on the soap.");
            entMan.DeleteEntity(mob);
            Assert.That(entMan.Deleted(mob), Is.True);
            Assert.That(trigger.Colliding, Does.Not.Contain(mob));
        });

        await pair.CleanReturnAsync();
    }
#pragma warning restore RA0002
}
