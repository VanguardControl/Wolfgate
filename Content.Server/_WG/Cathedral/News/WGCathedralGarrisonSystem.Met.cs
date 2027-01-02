using Content.Server._WG.Cathedral.People;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Numob;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.News;

/// <summary>A squad that has met whom it hunts goes after them at once. One that has only heard them stays until it is sent, and then waits for the bell.</summary>
public sealed partial class WGCathedralGarrisonSystem
{
    [Dependency] private NumobSystem _numob = default!;

    /// <summary>A bullet that goes by is as good as one that hits.</summary>
    private void OnShotAt(Entity<WGTimetableWalkerComponent> ent, ref MobNearMissEvent args)
    {
        if (SquadOf(ent) is { } squad && HasComp<WGCathedralVisitorComponent>(_world.Outside(_numob.Attacker(args.Shooter))))
            squad.Met = _timing.CurTime;
    }

    /// <summary>
    /// Looks whether a squad has seen anybody it hunts, or been hurt by them, and has it go after them if so. Those who stand near by and wait for the bell
    /// go in with it.
    /// </summary>
    private void Meet(Entity<WGTimetableComponent> ground, WGBeadleSquad squad, List<EntityUid> men, TimeSpan now)
    {
        if (squad.Order is not { } uid || !TryComp<WGSquadComponent>(uid, out var order))
            return;

        if (order.ContactAt is { } seen && (squad.Met is not { } met || met < seen))
            squad.Met = seen;

        // It lets go of them when it has forgotten where they were, or has nobody in mind any more.
        if (squad.Met is { } last && (now - last > Remembers || now - last > CalmFor && !men.Exists(man => _senses.InContact(man))))
            squad.Met = null;

        _squads.SetPursues((uid, order), squad.Met != null || squad.Errand?.Stage == WGErrandStage.In);
        if (squad.Met == null || men.Count == 0)
            return;

        var at = At(men[0]);
        foreach (var other in Comp<WGCathedralGarrisonComponent>(ground).Squads)
        {
            if (other.Errand is { Search: null, Stage: WGErrandStage.Stand } stands && (stands.To - at).Length() < Square)
                GoIn(ground, other, stands, now);
        }
    }

    /// <summary>A squad that is on its way somewhere and meets somebody goes in without the bell. Whether it did.</summary>
    private bool GoesInEarly(Entity<WGTimetableComponent> ground, WGBeadleSquad squad, WGBeadleErrand errand, TimeSpan now)
    {
        // While some of them have still to come they wait for each other.
        if (squad.Met == null || errand is not { Short: not null, Search: null, Stage: not WGErrandStage.In })
            return false;

        GoIn(ground, squad, errand, now);
        return true;
    }

    /// <summary>Has a squad walk up to the place it was sent to, and look about there for a while.</summary>
    private void GoIn(Entity<WGTimetableComponent> ground, WGBeadleSquad squad, WGBeadleErrand errand, TimeSpan now)
    {
        errand.Stage = WGErrandStage.In;
        errand.Due = now + LooksFor;
        var men = Men(ground, squad);
        if (men.Count > 0 && TryComp<WGSquadComponent>(squad.Order, out var order))
            _squads.Command((squad.Order.Value, order), WGSquadOrder.Move, _squads.Footing(ground, errand.To, Middle(men)), new List<EntityCoordinates>());
    }
}
