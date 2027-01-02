using Content.Server._WG.JoinQueue;
using Content.Server._WG.RoundSetup;
using Content.Shared.Preferences;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.GameTicking;

public sealed partial class GameTicker
{
    [Dependency] private JoinQueueManager _joinQueue = default!;

    /// <summary>
    /// Forgets that a player was in the lobby, so the round start and the join commands pass over them while they wait
    /// in the queue. They are entered again when let in.
    /// </summary>
    public void WgForgetLobbyPlayer(NetUserId user)
    {
        _playerGameStatuses.Remove(user);
    }

    /// <summary>Takes the ready players who get no seat in the round out of its start.</summary>
    private void WGSeatReadyPlayers(List<ICommonSession> readyPlayers, Dictionary<NetUserId, HumanoidCharacterProfile> profiles)
    {
        var hosts = EntityManager.System<WGRoundSetupSystem>().CrewHosts();
        var without = EntityManager.System<WGSeatSystem>().StartRound(readyPlayers, hosts);
        readyPlayers.RemoveAll(player => without.Contains(player.UserId));
        foreach (var user in without)
        {
            profiles.Remove(user);
        }
    }
}
