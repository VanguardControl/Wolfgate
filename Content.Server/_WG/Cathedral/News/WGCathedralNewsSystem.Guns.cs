using Content.Shared._WG.Cathedral.Land;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.News;

/// <summary>A sentry gun, or whatever else shoots here with no player behind it. From its first shot it is somebody: they see it, hear it and hunt it.</summary>
public sealed partial class WGCathedralNewsSystem
{
    private static readonly ProtoId<NpcFactionPrototype> Theirs = "WGPilgrim";

    [Dependency] private NpcFactionSystem _factions = default!;

    /// <summary>Those that have shot, for as long as they stand.</summary>
    private readonly HashSet<EntityUid> _guns = new();

    /// <summary>Whether something that shoots on the Shard's ground is nobody they know yet, and no player.</summary>
    private bool IsGun(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && CompOrNull<WGCathedralLayerComponent>(Transform(uid).MapUid)?.Ground == true
               && HasComp<MobStateComponent>(uid) && _mobs.IsAlive(uid) && !HasComp<ActorComponent>(uid)
               && !HasComp<WGWatcherComponent>(uid) && !_world.Belongs(uid) && !_factions.IsFactionFriendly(Theirs, uid);
    }

    private void MindGuns(TimeSpan now)
    {
        _guns.RemoveWhere(gun => !IsGun(gun));
        foreach (var gun in _guns)
        {
            var visitor = Mute(gun, now);
            (visitor.Conduct, visitor.Worst) = (WGConduct.Armed, 0f);
            _visitors.Add((gun, visitor, _transform.GetWorldPosition(gun)));
        }
    }
}
