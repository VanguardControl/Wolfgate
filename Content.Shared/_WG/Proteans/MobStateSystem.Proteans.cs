using Content.Shared._WG.Proteans;
using Content.Shared.Emoting;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Speech;
using Content.Shared.Standing;

namespace Content.Shared.Mobs.Systems;

public partial class MobStateSystem
{
    /// <summary>
    /// Whether a downed host's own state lets this through because the Protean they wear drives the body: while
    /// critical everything but speech and emotes, while dead only walking, turning and standing.
    /// </summary>
    private bool WgProteanDrives(EntityUid target, MobStateComponent component, CancellableEntityEventArgs args)
    {
        if (!HasComp<WGProteanControlledComponent>(target))
            return false;

        return component.CurrentState switch
        {
            MobState.Critical => args is not (SpeakAttemptEvent or EmoteAttemptEvent),
            MobState.Dead => args is UpdateCanMoveEvent or ChangeDirectionAttemptEvent or StandAttemptEvent,
            _ => false,
        };
    }

    /// <summary>A critical host the Protean they wear drives counts as conscious, so their hands work.</summary>
    private bool WgProteanDrivesConscious(Entity<MobStateComponent> ent)
    {
        return ent.Comp.CurrentState == MobState.Critical && HasComp<WGProteanControlledComponent>(ent);
    }
}
