using System.Linq;
using Content.Server._WG.LobbyManifest;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.LobbyManifest;

/// <summary>The lobby manifest lists player characters only, by name (#1432).</summary>
[TestFixture]
[TestOf(typeof(WGLobbyManifestSystem))]
public sealed class WGLobbyManifestTest
{
    [Test]
    public async Task ListsPlayersButNotNpcsOrGhosts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var minds = entMan.System<SharedMindSystem>();
        var map = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);

        await server.WaitPost(() =>
        {
            minds.WipeMind(session.ContentData()?.Mind);
            var player = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.System<MetaDataSystem>().SetEntityName(player, "Manifest Player");
            var npc = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.System<MetaDataSystem>().SetEntityName(npc, "Manifest Npc");
            var mind = minds.CreateMind(session.UserId).Owner;
            minds.TransferTo(mind, player);
            entMan.System<SharedRoleSystem>().MindAddJobRole(mind, silent: true, jobPrototype: "Passenger");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<WGLobbyManifestSystem>().Answers(session), Is.False,
                "A player in the round shouldn't be answered, even with a modified client.");

            var entries = entMan.System<WGLobbyManifestSystem>().Entries();
            var names = entries.Select(e => e.Name).ToList();
            Assert.That(names, Does.Contain("Manifest Player"), "A player's character should be listed.");
            Assert.That(names, Does.Not.Contain("Manifest Npc"), "A body no player owns shouldn't be.");

            // A Passenger outside any company shows the job's icon, with no company rank or faction colour.
            var player = entries.Single(e => e.Name == "Manifest Player");
            Assert.That(player.JobIcon?.Id, Is.EqualTo("JobIconPassenger"));
            Assert.That(player.CompanyRank, Is.Zero);
            Assert.That(player.FactionColor, Is.Null);
        });

        // A ghost isn't a character in the round.
        await server.WaitPost(() =>
        {
            var ghost = entMan.SpawnEntity("MobObserver", map.GridCoords);
            entMan.System<MetaDataSystem>().SetEntityName(ghost, "Manifest Ghost");
            minds.TransferTo(session.ContentData()!.Mind!.Value, ghost);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<WGLobbyManifestSystem>().Entries().Select(e => e.Name), Does.Not.Contain("Manifest Ghost"));
            Assert.That(entMan.System<WGLobbyManifestSystem>().Answers(session), Is.False, "A ghost shouldn't be answered.");
        });

        // Out of the round, as in the lobby, the player is answered.
        await server.WaitAssertion(() =>
        {
            minds.WipeMind(session.ContentData()?.Mind);
            Assert.That(entMan.System<WGLobbyManifestSystem>().Answers(session), Is.True, "A player in the lobby should be answered.");
        });
        await pair.CleanReturnAsync();
    }
}
