using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Echo;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Vigil: nothing without a yes, then where they are and how they are, until either of them ends it.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicVigilSystem))]
public sealed class WGPsionicVigilTest
{
    private const string Echo = "WGPsionicEcho";

    [Test]
    public async Task AVigilNeedsAYesAndEitherOfThemCanEndIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var vigils = server.System<WGPsionicVigilSystem>();
        var ask = server.System<WGPsionicAskSystem>();
        EntityUid mob = default, second = default, friend = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(500f, 1200f), map.MapId));
            second = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(500f, 1202f), map.MapId));
            friend = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(503f, 1200f), map.MapId));
            var minds = server.System<SharedMindSystem>();
            var session = server.PlayerMan.Sessions.First();
            var mind = minds.CreateMind(session.UserId, "Tester");
            minds.TransferTo(mind, friend, mind: mind.Comp);
            minds.SetUserId(mind, session.UserId, mind.Comp);
            server.PlayerMan.SetAttachedEntity(session, friend);

            var ent = psionics.MakePsion(mob, 2, Echo).Value;
            var other = psionics.MakePsion(second, 1, Echo).Value;
            psionics.SetHolds(ent, 2);
            psionics.SetHolds(other, 1);

            Assert.That(psionics.TryCast(ent, "WGPsionicVigil", friend, null), "somebody with a player couldn't be asked.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(1));
            Assert.That(vigils.WatchedBy(mob), Is.Null, "it began before they had answered.");
            Assert.That(psionics.TryCast(other, "WGPsionicVigil", friend, null), Is.False, "they had two questions at once.");

            Assert.That(ask.Answer(friend, false));
            Assert.That(ent.Comp.Holds, Is.EqualTo(2), "a no still cost Holds.");
            Assert.That(vigils.WatchedBy(mob), Is.Null, "a no was taken as a yes.");
            Assert.That(ask.CanAsk(mob, friend), Is.False, "they can be asked again at once.");

            Assert.That(psionics.TryCast(other, "WGPsionicVigil", friend, null), "somebody else's no counted against this one.");
            Assert.That(ask.Answer(friend, true));
            Assert.That(vigils.WatchedBy(second), Is.EqualTo(friend));
            Assert.That(entMan.GetComponent<WGPsionicVigilComponent>(second).State, Is.EqualTo(WGPsionicVigilState.Well));
            server.System<SharedTransformSystem>().SetMapCoordinates(friend, new MapCoordinates(new Vector2(560f, 1200f), map.MapId));
            server.System<MobStateSystem>().ChangeMobState(friend, MobState.Dead);
        });

        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            var vigil = entMan.GetComponent<WGPsionicVigilComponent>(second);
            Assert.That(vigil.At.X, Is.EqualTo(560f).Within(1f), "sixty tiles was too far to feel them.");
            Assert.That(vigil.State, Is.EqualTo(WGPsionicVigilState.Dead), "their death went by unnoticed.");

            var alert = new WGPsionicVigilAlertEvent { User = friend, AlertId = "WGPsionicVigil" };
            entMan.EventBus.RaiseLocalEvent(friend, alert);
            Assert.That(vigils.WatchedBy(second), Is.Null, "they couldn't send the Esper away.");

            vigils.Keep(mob, friend);
            var again = new WGPsionicEntityActionEvent { Performer = mob, Target = friend, Power = "WGPsionicVigil" };
            entMan.EventBus.RaiseLocalEvent(mob, again);
            Assert.That(again.Handled);
            Assert.That(vigils.WatchedBy(mob), Is.Null, "using it again didn't end it.");
            Assert.That(entMan.GetComponent<WGPsionComponent>(mob).Holds, Is.EqualTo(2), "letting go cost Holds.");
        });

        await pair.CleanReturnAsync();
    }
}
