using Robust.Shared.Player;

namespace Content.Server._WG.StationRoles;

public sealed partial class WGStationSalarySystem
{
    /// <summary>The salaried job a body is on duty in, or null if it earns no wage as things stand.</summary>
    public string? PaidJob(EntityUid body)
    {
        return TryComp<WGStationRoleComponent>(body, out var role) && TryComp<ActorComponent>(body, out var actor)
               && actor.PlayerSession.UserId == role.User
               && (!_crews.IsInCrew(role.User) || _crews.IsInFactionCrew(role.User))
            ? role.Job
            : null;
    }

    /// <summary>Pays a body on duty something on top of its wage, into the bank the wage goes to.</summary>
    public bool TryPayBonus(EntityUid body, int amount)
    {
        return PaidJob(body) != null
               && Deposit(body, Comp<WGStationRoleComponent>(body), Comp<ActorComponent>(body).PlayerSession, amount);
    }
}