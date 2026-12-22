using System.Linq;
using Content.Shared._WG.RoundSetup;
using Content.Shared._WG.ShipAi;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.RoundSetup;

/// <summary>Crews led by their ship's AI.</summary>
public sealed partial class WGRoundSetupSystem
{
    /// <summary>The jobs a member may pick for themselves: only the leader can be the ship's AI without an opening.</summary>
    private static WGRoundSetupJob[] OwnJobs(Lobby lobby, NetUserId user, List<WGRoundSetupJob> jobs) =>
        jobs.Where(job => job.Id != WGShipAiRules.Job || lobby.Host == user).ToArray();

    /// <summary>
    /// Settles what a change of leader, job or ship leaves behind: a former leader gives up the AI job, and a ship the
    /// leader can no longer buy in their job is dropped. True when anything changed.
    /// </summary>
    private bool SyncShipAi()
    {
        var changed = false;
        foreach (var lobby in _lobbies.Values)
        {
            foreach (var (user, member) in lobby.Members)
            {
                if (user == lobby.Host || member.Spawned || member.RoleId != null || member.Job != WGShipAiRules.Job)
                    continue;

                member.Job = null;
                member.Station = null;
                UnreadyMember(user, member);
                changed = true;
            }

            changed |= DropCorelessShip(lobby);
        }

        return changed;
    }

    /// <summary>Clears an unbought ship without a core once the leader means to be its AI.</summary>
    private bool DropCorelessShip(Lobby lobby)
    {
        if (lobby.Started || lobby.HangarLicence != null || lobby.Scenario != WGRoundScenario.Ship || lobby.Vessel == null ||
            lobby.Members[lobby.Host].Job != WGShipAiRules.Job || _ships.IsVesselAvailable(lobby.Vessel, lobby.Faction, WGShipAiRules.Job))
            return false;

        _ships.RemoveScenario(lobby.Id);
        lobby.Vessel = null;
        ResetContributions(lobby);
        return true;
    }
}
