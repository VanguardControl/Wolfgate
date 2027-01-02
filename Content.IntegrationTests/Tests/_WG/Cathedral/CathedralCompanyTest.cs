#nullable enable
using System.Collections;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.IntegrationTests.Tests._WG.RoundSetup;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.RoundSetup;
using Content.Shared._WG.Cathedral.Strange;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>A crew that calls the roll on the Shard counts one more than it came with.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralCompanySystem))]
public sealed class CathedralCompanyTest
{
    private const int CrewSize = 3, FirstCrew = 9101;

    /// <summary>Two crews call it at the same time. Each hears one more answer than there are of them, and not the other's.</summary>
    [Test]
    public async Task OneMoreAnswers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var ent = watch.Ent;
        var spy = server.System<WGCrewRadioTestSystem>();
        var players = (await server.AddDummySessions(CrewSize * 2 - 1)).Prepend(pair.Player!).ToArray();
        var bodies = new EntityUid[players.Length];
        // Where nobody comes by: across from both roads.
        await server.WaitPost(() =>
        {
            for (var i = 0; i < players.Length; i++)
            {
                bodies[i] = ent.SpawnAttachedTo("MobHuman", new EntityCoordinates(watch.Ground, watch.Centre + new Vector2(86f + i, 0f)));
                server.PlayerMan.SetAttachedEntity(players[i], bodies[i]);
                ent.EnsureComponent<WGCrewRadioTestReceiverComponent>(bodies[i]);
            }
        });
        await CathedralTestGround.Done(pair, () => bodies.All(ent.HasComponent<WGCathedralVisitorComponent>));
        await server.WaitAssertion(() =>
        {
            foreach (var body in bodies)
            {
                Assert.That(ent.TryGetComponent(body, out WGCathedralVisitorComponent? visitor), Is.True, "Nobody wonders about them.");
                Assert.That(visitor!.Kept, Is.Not.Empty);
                // They have been there for long enough.
                typeof(WGCathedralVisitorComponent).GetField(nameof(WGCathedralVisitorComponent.Came))!.SetValue(visitor, watch.Now - TimeSpan.FromMinutes(10));
                ent.EnsureComponent<WGCathedralCompanyComponent>(body).Own = visitor.Own;
            }

            Enlist(ent, FirstCrew, "Late Supper", players[..CrewSize]);
            Enlist(ent, FirstCrew + 1, "Ebb Tide", players[CrewSize..]);
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);

        // By turns, as if they were one.
        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < CrewSize; i++)
            {
                spy.Deliveries.Clear();
                watch.Speak(bodies[i], $":k This is number {i}.");
                Assert.That(spy.Deliveries.Select(one => one.Receiver), Is.EquivalentTo(bodies[..CrewSize]), "Their radio doesn't work.");
                watch.Speak(bodies[CrewSize + i], $":k This is number {i}.");
            }

            spy.Deliveries.Clear();
        });
        await PlanetFixture.RunWorldSeconds(pair, 4f);
        await server.WaitAssertion(() =>
        {
            var here = server.ResolveDependency<ILocalizationManager>().GetString("wg-cathedral-here");
            Assert.That(spy.Deliveries, Has.Count.EqualTo(bodies.Length), "Nobody answers, or somebody does more than once.");
            foreach (var crew in new[] { bodies[..CrewSize], bodies[CrewSize..] })
            {
                var name = ent.GetComponent<WGCathedralVisitorComponent>(crew[^1]).Kept;
                var heard = spy.Deliveries.Where(one => crew.Contains(one.Receiver)).ToList();
                Assert.That(heard.Select(one => one.Receiver), Is.EquivalentTo(crew));
                Assert.That(heard.All(one => one.Text.Contains(here) && one.Text.Contains(name)), Is.True, $"It isn't {name} who answers: {string.Join(" ", heard.Select(one => one.Text))}");
            }

            foreach (var crew in new[] { FirstCrew, FirstCrew + 1 })
            {
                Crews(ent).Remove(crew);
            }
        });
        await pair.CleanReturnAsync();
    }

    private static IDictionary Crews(IEntityManager ent)
    {
        return (IDictionary) typeof(WGRoundSetupSystem).GetField("_lobbies", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(ent.System<WGRoundSetupSystem>())!;
    }

    /// <summary>Makes a crew of some players, who are in the round as they are.</summary>
    private static void Enlist(IEntityManager ent, int id, string title, ICommonSession[] players)
    {
        var lobbyType = typeof(WGRoundSetupSystem).GetNestedType("Lobby", BindingFlags.NonPublic)!;
        var memberType = typeof(WGRoundSetupSystem).GetNestedType("Member", BindingFlags.NonPublic)!;
        var lobby = Activator.CreateInstance(lobbyType, nonPublic: true)!;
        lobbyType.GetField("Id")!.SetValue(lobby, id);
        lobbyType.GetField("Host")!.SetValue(lobby, (NetUserId) players[0].UserId);
        lobbyType.GetField("Title")!.SetValue(lobby, title);
        lobbyType.GetField("Started")!.SetValue(lobby, true);
        var roster = (IDictionary) lobbyType.GetField("Members")!.GetValue(lobby)!;
        foreach (var player in players)
        {
            var member = Activator.CreateInstance(memberType, nonPublic: true)!;
            memberType.GetField("Name")!.SetValue(member, player.Name);
            memberType.GetField("Spawned")!.SetValue(member, true);
            memberType.GetField("Body")!.SetValue(member, player.AttachedEntity);
            roster[player.UserId] = member;
        }

        Crews(ent)[id] = lobby;
    }
}
