using System.Numerics;
using Content.Server._WG.Proteans;
using Content.Shared._WG.Proteans;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>A Protean giving its own mass to another: it heals the receiver over time, and regrows a collapsed one.</summary>
[TestFixture]
[TestOf(typeof(WGNanomassSystem))]
public sealed class ProteanShareTest
{
    private const string Protean = "MobWGProtean";

    [Test]
    public async Task ShareMassTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();

        await server.WaitAssertion(() =>
        {
            var giver = entities.SpawnAttachedTo(Protean, map.GridCoords);
            var taker = entities.SpawnAttachedTo(Protean, map.GridCoords.Offset(new Vector2(1f, 0f)));
            var godmode = entities.System<SharedGodmodeSystem>();
            godmode.EnableGodmode(giver);
            var give = (giver, entities.GetComponent<WGNanomassComponent>(giver));

            nanomass.SetMass(giver, 50f);
            nanomass.SetMass(taker, 20f);
            Assert.That(nanomass.TryShare(give, taker), "the giver should share");
            Assert.That(nanomass.GetMass(giver), Is.EqualTo(40f).Within(0.01f), "a share gives 10");
            Assert.That(nanomass.GetMass(taker), Is.EqualTo(30f).Within(0.01f));
            Assert.That(entities.GetComponent<WGNanomassComponent>(taker).FedUntil, Is.GreaterThan(server.Timing.CurTime),
                "the receiver should heal faster for it");

            // The giver keeps 15 for itself.
            nanomass.SetMass(giver, 18f);
            Assert.That(nanomass.TryShare(give, taker), "a giver with a little to spare still shares");
            Assert.That(nanomass.GetMass(giver), Is.EqualTo(15f).Within(0.01f), "only what's above the reserve goes");
            Assert.That(nanomass.TryShare(give, taker), Is.False, "a giver at its reserve can't share");

            // A collapsed Protean's seed takes the mass towards a new body.
            nanomass.SetMass(taker, 0f);
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(taker));
            nanomass.SetMass(giver, 60f);
            Assert.That(nanomass.TryShare(give, taker), "the giver should share with a seed");
            Assert.That(nanomass.GetMass(taker), Is.EqualTo(10f).Within(0.01f), "the seed should hold the shared mass");
        });

        await pair.CleanReturnAsync();
    }
}
