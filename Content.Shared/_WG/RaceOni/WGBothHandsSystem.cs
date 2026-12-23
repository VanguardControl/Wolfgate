using Content.Shared._WG.RaceOni.HoldDoor;
using Content.Shared._WG.RaceOni.ShoulderLoad;
using Content.Shared.Interaction.Events;
using Content.Shared.Pulling.Events;

namespace Content.Shared._WG.RaceOni;

/// <summary>Keeps someone with a crate on their shoulder or a door on their back from punching, shoving or grabbing anyone.</summary>
public sealed partial class WGBothHandsSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShoulderingComponent, AttackAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGShoulderingComponent, StartPullAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGHoldingDoorComponent, AttackAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGHoldingDoorComponent, StartPullAttemptEvent>(OnAttempt);
    }

    private void OnAttempt(EntityUid uid, IComponent component, CancellableEntityEventArgs args)
    {
        args.Cancel();
    }
}
