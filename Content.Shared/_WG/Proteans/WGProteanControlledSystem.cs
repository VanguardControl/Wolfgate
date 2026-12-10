using Content.Shared.Emoting;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Speech;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// The predicted side of a Protean driving its host: a dead body walks slowly, and the host waiting inside can't
/// speak. What a downed body may do at all is decided in <c>MobStateSystem.Proteans.cs</c>.
/// </summary>
public sealed class WGProteanControlledSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanControlledComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<WGProteanPassengerComponent, SpeakAttemptEvent>(OnPassengerSpeak);
        SubscribeLocalEvent<WGProteanPassengerComponent, EmoteAttemptEvent>(OnPassengerEmote);
    }

    private void OnSpeed(Entity<WGProteanControlledComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (_mobState.IsDead(ent))
            args.ModifySpeed(ent.Comp.DeadSpeed, ent.Comp.DeadSpeed);
    }

    private void OnPassengerSpeak(EntityUid uid, WGProteanPassengerComponent comp, SpeakAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnPassengerEmote(EntityUid uid, WGProteanPassengerComponent comp, EmoteAttemptEvent args)
    {
        args.Cancel();
    }
}
