using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN;
using Content.Server.NPC;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcSquads;

/// <summary>
/// Valid while a squad member has not reached where he was ordered; it comes before the fight in his plan, so he runs
/// there first. On another grid he goes by the docks between, or steps down from a landed ship.
/// </summary>
[NumobRequires(typeof(WGSquadMemberComponent))]
public sealed partial class WGSquadMoveOperator : HTNOperator
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    private MobNavigationSystem _navigation = default!;

    /// <summary>How near a place on the way to another grid he has to come.</summary>
    private const float WaypointRange = 0.6f;

    /// <summary>Blackboard key for the ordered position.</summary>
    [DataField, NumobKey(true)]
    public string TargetKey = "WGSquadMove";

    /// <summary>Blackboard key for the distance at which the member stops.</summary>
    [DataField, NumobKey(true)]
    public string RangeKey = "WGSquadMoveRange";

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _navigation = sysManager.GetEntitySystem<MobNavigationSystem>();
    }

    public override async Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard, CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entities.TryGetComponent<WGSquadMemberComponent>(owner, out var member) || member.MoveOrder is not { } order
            || _timing.CurTime >= member.MoveUntil || !order.IsValid(_entities))
            return (false, null);

        var xform = _entities.GetComponent<TransformComponent>(owner);
        if (xform.Coordinates.TryDistance(_entities, order, out var distance) && distance <= member.MoveRange)
            return (false, null);

        // Shut in a landed ship's hold he has no way there.
        if (_navigation.IsShutIn(owner, order))
            return (false, null);

        var next = _navigation.Waypoint(owner, order, member.MoveRange);
        return (true, new Dictionary<string, object> { { TargetKey, next }, { RangeKey, next.Equals(order) ? member.MoveRange : WaypointRange } });
    }
}
