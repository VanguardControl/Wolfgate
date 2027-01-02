using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Psionics.Progression;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.Psionics.Undertow;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The lanterns lead an Esper with Sense on towards the nearest shrine, and keep ahead of one who flies after them.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicLanternSystem))]
public sealed class WGPsionicLanternTest
{
    private const float Pace = 6f;

    [Test]
    public async Task TheyLeadTheWayHoweverTheEsperMoves()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var lanterns = client.System<WGPsionicLanternSystem>();
        var mob = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            entMan.Spawn(WGPsionicShrineSystem.RelicShrine, new MapCoordinates(new Vector2(900f, 500f), map.MapId));
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(500f, 500f), map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
            server.System<WGPsionicsSystem>().MakePsion(mob);
        });

        await pair.RunTicksSync(pair.SecondsToTicks(5f));
        await client.WaitAssertion(() => Assert.That(Lit(), Is.Empty, "lanterns were lit for somebody without Sense on."));
        await server.WaitAssertion(() => Assert.That(server.System<WGPsionicUndertowSystem>().ToggleLook(mob)));
        await pair.RunTicksSync(pair.SecondsToTicks(3f));
        await client.WaitAssertion(() => Leading("standing still"));

        foreach (var way in new[] { Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY })
        {
            var from = Vector2.Zero;
            await client.WaitPost(() => from = Standing());

            // Nobody keeps their pace in space without being pushed.
            for (var i = 0; i < 20; i++)
            {
                await server.WaitPost(() => physics.SetLinearVelocity(mob, way * Pace));
                await pair.RunTicksSync(pair.SecondsToTicks(0.25f));
            }

            await client.WaitAssertion(() =>
            {
                Assert.That(Vector2.Dot(Standing() - from, way), Is.GreaterThan(Pace * 3f), $"the Esper never moved {way}.");
                Leading($"moving {way}");
            });
        }

        await server.WaitPost(() => physics.SetLinearVelocity(mob, Vector2.Zero));
        await pair.CleanReturnAsync();

        Vector2 Standing() => client.System<SharedTransformSystem>().GetWorldPosition(client.AttachedEntity!.Value);

        List<Vector2> Lit() => lanterns.Lanterns.Where(lantern => lantern.Shown * lanterns.Shown > 0.5f).Select(lantern => lantern.From).ToList();

        void Leading(string doing)
        {
            var lit = Lit();
            Assert.That(lit, Has.Count.GreaterThanOrEqualTo(2), $"too few lanterns to follow while {doing}.");
            Assert.That(lit.Min(at => at.X), Is.GreaterThan(0f), $"a lantern led the other way while {doing}.");
            Assert.That(lit.Max(at => at.X), Is.GreaterThan(6f), $"the lanterns bunched up round the Esper while {doing}.");
            Assert.That(lit.Max(at => Math.Abs(at.Y)), Is.LessThan(4.5f), $"the lanterns strayed from the way while {doing}.");
        }
    }
}
