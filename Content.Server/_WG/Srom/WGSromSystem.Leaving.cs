using Content.Server._WG.RaceSkrell.Depth;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.SSDIndicator;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Server._WG.Srom;

/// <summary>On a sleeping body whose player is in the Srom, or about to be.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGSromSleeperComponent : Component;

/// <summary>What takes a visitor back to their body besides waking up. The rules are the ones of the Shared Dream.</summary>
public sealed partial class WGSromSystem
{
    [Dependency] private WGSkrellDepthSystem _depth = default!;

    private void InitializeLeaving()
    {
        SubscribeLocalEvent<WGSromSleeperComponent, DamageChangedEvent>(OnHurt);
        SubscribeLocalEvent<WGSromSleeperComponent, StunnedEvent>(OnStunned);
        SubscribeLocalEvent<WGSromSleeperComponent, CuffedStateChangeEvent>(OnCuffed);
        SubscribeLocalEvent<WGSromSleeperComponent, PullStartedMessage>(OnPulled);
        SubscribeLocalEvent<WGSromSleeperComponent, EntParentChangedMessage>(OnParentChanged);
        SubscribeLocalEvent<WGSromSleeperComponent, EntGotInsertedIntoContainerMessage>(OnInserted);
        // Ahead of the mind system, which would hand the player to the avatar for good.
        SubscribeLocalEvent<WGSromSleeperComponent, EntityTerminatingEvent>(OnTerminating, before: new[] { typeof(MindSystem) });
        SubscribeLocalEvent<GhostAttemptHandleEvent>(OnGhostAttempt);
    }

    private void OnHurt(Entity<WGSromSleeperComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased)
            Interrupt(ent);
    }

    private void OnStunned(Entity<WGSromSleeperComponent> ent, ref StunnedEvent args) => Interrupt(ent);

    private void OnCuffed(Entity<WGSromSleeperComponent> ent, ref CuffedStateChangeEvent args) => Interrupt(ent);

    private void OnPulled(Entity<WGSromSleeperComponent> ent, ref PullStartedMessage args) => Interrupt(ent);

    private void OnParentChanged(Entity<WGSromSleeperComponent> ent, ref EntParentChangedMessage args) => Interrupt(ent);

    private void OnInserted(Entity<WGSromSleeperComponent> ent, ref EntGotInsertedIntoContainerMessage args) => Interrupt(ent);

    private void OnTerminating(Entity<WGSromSleeperComponent> ent, ref EntityTerminatingEvent args)
    {
        WakeBody(ent);
    }

    /// <summary>Ends the visit at the next check.</summary>
    private void Interrupt(EntityUid body)
    {
        if (FindBody(body) is { } pool)
            pool.Interrupted = true;
    }

    // A player who asks to ghost only wakes, and can ask again from their own body by the usual rules. Anything else that
    // makes a ghost of them, such as an admin who takes over the body, ends the visit and goes on.
    private void OnGhostAttempt(GhostAttemptHandleEvent args)
    {
        if (args.Handled || !EndFor(args.Mind.VisitingEntity) || !args.CanReturnGlobal)
            return;

        args.Handled = true;
        args.Result = false;
    }

    /// <summary>Ends the visit of whoever sleeps in this body at once and wakes them.</summary>
    public void WakeBody(EntityUid body)
    {
        if (FindBody(body) is { } pool)
            Close(pool);
    }

    /// <summary>Ends the visit of whoever is in this avatar, before their mind goes anywhere else. False if it is none.</summary>
    public bool EndFor(EntityUid? avatar)
    {
        if (avatar is not { } uid || FindAvatar(uid) is not { } pool)
            return false;

        Close(pool);
        return true;
    }

    /// <summary>The sleeping body of whoever is in this avatar, or null if it is none.</summary>
    public EntityUid? BodyOf(EntityUid avatar)
    {
        return FindAvatar(avatar) is { } pool ? (pool.Host.Avatar == avatar ? pool.Host : pool.Guest!).Body : null;
    }

    /// <summary>A visitor hasn't left the game, so their body shouldn't look as if they had.</summary>
    private void SetAway(EntityUid body, bool away)
    {
        if (!TryComp<SSDIndicatorComponent>(body, out var ssd))
            return;

        ssd.IsSSD = away;
        Dirty(body, ssd);
    }
}
