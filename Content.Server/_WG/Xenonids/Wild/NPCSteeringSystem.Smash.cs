using Content.Server.NPC.Components;
using Content.Server.NPC.Pathfinding;
using Content.Shared.Climbing.Events;
using ClimbableComponent = Content.Shared.Climbing.Components.ClimbableComponent;
using ClimbingComponent = Content.Shared.Climbing.Components.ClimbingComponent;

namespace Content.Server.NPC.Systems;

public sealed partial class NPCSteeringSystem
{
    /// <summary>
    /// Whether an NPC that can both climb and smash has to smash: nothing in its way can be climbed, such as a barricade
    /// topped with barbed wire or an autodoc.
    /// </summary>
    internal bool WgMustSmash(EntityUid uid, NPCSteeringComponent component, List<EntityUid> obstacles)
    {
        if ((component.Flags & PathFlags.Smashing) == 0x0 || obstacles.Count == 0)
            return false;

        // Already on its way over.
        if (TryComp<ClimbingComponent>(uid, out var climbing) && (climbing.IsClimbing || climbing.NextTransition != null))
            return false;

        foreach (var ent in obstacles)
        {
            if (!TryComp<ClimbableComponent>(ent, out var climbable) || !_climb.CanVault(climbable, uid, uid, out _))
                continue;

            // The obstacle has the last word, as when the climb starts.
            var attempt = new AttemptClimbEvent(uid, uid, ent);
            RaiseLocalEvent(ent, ref attempt);
            if (!attempt.Cancelled)
                return false;
        }

        return true;
    }
}
