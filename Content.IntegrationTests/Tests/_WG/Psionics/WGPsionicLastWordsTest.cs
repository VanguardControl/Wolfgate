using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Echo;
using Content.Server._WG.Psionics.Persistence;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared.Chat;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Echo of the Dead: a place keeps what was said as somebody died there, whose voice it was, and no names.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicLastWordsSystem))]
public sealed class WGPsionicLastWordsTest
{
    private const string Echo = "WGPsionicEcho";

    [Test]
    public async Task APlaceKeepsWhatWasSaidAsSomebodyDied()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var words = server.System<WGPsionicLastWordsSystem>();
        var chat = server.System<ChatSystem>();
        var spot = new Vector2(500f, 1300f);
        EntityUid mob = default, victim = default, killer = default, stray = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(spot + new Vector2(60f, 0f), map.MapId));
            victim = entMan.Spawn("MobHuman", new MapCoordinates(spot, map.MapId));
            killer = entMan.Spawn("MobHuman", new MapCoordinates(spot + new Vector2(2f, 0f), map.MapId));
            stray = entMan.Spawn("MobHuman", new MapCoordinates(spot + new Vector2(30f, 0f), map.MapId));
            var minds = server.System<SharedMindSystem>();
            var session = server.PlayerMan.Sessions.First();
            var mind = minds.CreateMind(session.UserId, "Tester");
            minds.TransferTo(mind, victim, mind: mind.Comp);
            minds.SetUserId(mind, session.UserId, mind.Comp);

            chat.TrySendInGameICMessage(stray, "nobody here will know this", InGameICChatType.Speak, false);
            chat.TrySendInGameICMessage(killer, "you should have paid", InGameICChatType.Speak, false);
            chat.TrySendInGameICMessage(victim, "please don't", InGameICChatType.Speak, false);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            server.System<MobStateSystem>().ChangeMobState(victim, MobState.Dead);
            // The rest of what dies here was nobody.
            server.System<MobStateSystem>().ChangeMobState(stray, MobState.Dead);
            Assert.That(entMan.Count<WGPsionicLastWordsMarkComponent>(), Is.EqualTo(1), "one player died here, once.");

            var place = new EntityCoordinates(map.MapUid, spot);
            var echo = words.Nearest(place, 2f);
            Assert.That(echo, Is.Not.Null, "the place kept nothing.");
            Assert.That(entMan.GetComponent<VisibilityComponent>(echo!.Value).Layer, Is.EqualTo((ushort) WGPsionics.UndertowLayer), "everybody can see it.");

            var ent = psionics.MakePsion(mob, 2, Echo).Value;
            psionics.SetHolds(ent, 2);
            Assert.That(psionics.TryCast(ent, "WGPsionicLastWords", null, new EntityCoordinates(map.MapUid, spot + new Vector2(60f, 0f))), Is.False,
                "it heard somebody who died sixty tiles away.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(2));

            server.System<SharedTransformSystem>().SetMapCoordinates(mob, new MapCoordinates(spot + new Vector2(0f, 1f), map.MapId));
            Assert.That(psionics.TryCast(ent, "WGPsionicLastWords", null, place), "an Esper on the spot heard nothing.");
            Assert.That(ent.Comp.Holds, Is.Zero);

            var lines = words.Lines(mob, echo.Value.Comp);
            Assert.That(lines, Has.Count.EqualTo(4), string.Join(" | ", lines));
            Assert.Multiple(() =>
            {
                Assert.That(lines[1], Does.StartWith("Somebody:").And.Contains("You should have paid"));
                Assert.That(lines[2], Does.StartWith("Their own voice:").And.Contains("Please don't"));
                Assert.That(string.Join(' ', lines), Does.Not.Contain("obody here"), "it kept what was said thirty tiles away.");
                Assert.That(string.Join(' ', lines), Does.Not.Contain(entMan.GetComponent<MetaDataComponent>(killer).EntityName), "it gave away a name.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ABodyItsPlayerHasLeftStillLeavesAnEcho()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var left = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            entMan.EnsureComponent<WGPsionicCharacterComponent>(left);
            server.System<MobStateSystem>().ChangeMobState(left, MobState.Dead);
            Assert.That(server.System<WGPsionicLastWordsSystem>().Nearest(map.GridCoords, 2f), Is.Not.Null,
                "a player who had let go of their body before it died was nobody.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public void TheirOwnLastWordsAreAlwaysKept()
    {
        var dead = new EntityUid(5);
        var other = new EntityUid(6);
        WGPsionicSaid Said(int second, EntityUid who, string what) => new(TimeSpan.FromSeconds(second), who, default, what, false, "TauCetiBasic");

        var fell = new List<WGPsionicSaid> { Said(1, dead, "own") };
        fell.AddRange(Enumerable.Range(2, 8).Select(i => Said(i, other, $"fall {i}")));
        var died = Enumerable.Range(40, 8).Select(i => Said(i, other, $"death {i}")).ToList();

        var kept = WGPsionicLastWordsSystem.Choose(dead, fell, died);
        Assert.That(kept, Has.Count.EqualTo(6));
        Assert.That(kept, Is.Ordered.By(nameof(WGPsionicSaid.At)));
        Assert.That(kept[0].Words, Is.EqualTo("own"));
        Assert.That(kept.Count(said => said.Words.StartsWith("death")), Is.EqualTo(2), "what was said as they died was crowded out.");
        Assert.That(kept[^1].Words, Is.EqualTo("death 47"));
    }
}
