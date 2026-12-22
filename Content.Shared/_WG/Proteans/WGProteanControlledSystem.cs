using Content.Shared.Emoting;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Speech;
using Robust.Shared.Containers;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// The predicted side of a worn Protean and its host: a driven dead body walks slowly, the host waiting inside can't
/// speak or emote aloud, and a Protean host reaches its rider's harness. What a downed body may do at all is decided in
/// <c>MobStateSystem.Proteans.cs</c> and <c>SleepingSystem.Proteans.cs</c>.
/// </summary>
public sealed partial class WGProteanControlledSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanControlledComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<WGProteanPassengerComponent, SpeakAttemptEvent>(OnPassengerSpeak);
        SubscribeLocalEvent<WGProteanPassengerComponent, EmoteAttemptEvent>(OnPassengerEmote);
        SubscribeLocalEvent<WGProteanHostComponent, AccessibleOverrideEvent>(OnHostAccessible);
        SubscribeLocalEvent<WGProteanHarnessComponent, ContainerGettingRemovedAttemptEvent>(OnHarnessRemoveAttempt);
    }

    /// <summary>
    /// Whether this body's dying view is kept from whoever is in it: a Protean driving a critical or dead host sees
    /// through their eyes, not their injuries.
    /// </summary>
    public bool HidesDownedView(EntityUid body)
    {
        return HasComp<WGProteanControlledComponent>(body) && _mobState.IsIncapacitated(body);
    }

    /// <summary>
    /// Whether a Protean drives this body. Its own player is away or waits inside as a passenger, so nobody can answer
    /// for it: every consent and presence check says no meanwhile.
    /// </summary>
    public bool IsDriven(EntityUid body)
    {
        return TryComp(body, out WGProteanControlledComponent? driven) && !driven.Ending;
    }

    /// <summary>
    /// The body that belongs to whoever is in this one: the Protean behind a driven host or a sludge pet, the host behind
    /// a passenger, or else the body itself. What a player has agreed to is kept there.
    /// </summary>
    public EntityUid PlayersBody(EntityUid uid)
    {
        if (TryComp(uid, out WGProteanControlledComponent? driven) && !driven.Ending)
            return driven.Protean;

        if (TryComp(uid, out WGProteanPetComponent? pet) && pet.Protean.IsValid())
            return pet.Protean;

        return TryComp(uid, out WGProteanPassengerComponent? passenger) ? passenger.Host : uid;
    }

    /// <summary>The rider's harness inside a Protean host's own, or null when the host carries nobody that way.</summary>
    public EntityUid? RiderHarness(Entity<WGProteanHostComponent?> host)
    {
        if (!Resolve(host, ref host.Comp, false)
            || !TryComp(host.Comp.Protean, out WGProteanWornComponent? worn)
            || worn.Host != host.Owner
            || !_container.TryGetContainingContainer(worn.Harness, out var holder)
            || holder.ID != WGProteanWornComponent.StackContainer)
            return null;

        return worn.Harness;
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

    /// <summary>Reaching the rider's harness mustn't let the host pull it out; only the worn system takes it out, by force.</summary>
    private void OnHarnessRemoveAttempt(Entity<WGProteanHarnessComponent> ent, ref ContainerGettingRemovedAttemptEvent args)
    {
        if (args.Container.ID == WGProteanWornComponent.StackContainer)
            args.Cancel();
    }

    /// <summary>The rider's harness sits two containers deep, out of reach by the usual rules; it is open to its host.</summary>
    private void OnHostAccessible(Entity<WGProteanHostComponent> ent, ref AccessibleOverrideEvent args)
    {
        if (args.Handled || RiderHarness(ent.AsNullable()) != args.Target)
            return;

        args.Handled = true;
        args.Accessible = true;
    }
}
