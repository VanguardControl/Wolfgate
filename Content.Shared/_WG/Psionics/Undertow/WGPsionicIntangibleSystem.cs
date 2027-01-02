using Content.Shared.ActionBlocker;
using Content.Shared.Interaction.Events;
using Content.Shared.Projectiles;
using Robust.Shared.Network;
using Robust.Shared.Physics.Events;

namespace Content.Shared._WG.Psionics.Undertow;

/// <summary>Keeps what is only in the Undertow off every other plane: nothing is put on it, strikes it, carries it off or comes across it.</summary>
public sealed partial class WGPsionicIntangibleSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicIntangibleComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<WGPsionicIntangibleComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGPsionicIntangibleComponent, EntParentChangedMessage>(OnParentChanged);
        SubscribeLocalEvent<WGPsionicIntangibleComponent, GettingInteractedWithAttemptEvent>(OnInteractedWith);
        SubscribeLocalEvent<WGPsionicIntangibleComponent, GettingAttackedAttemptEvent>(OnAttacked);
        SubscribeLocalEvent<WGPsionicIntangibleComponent, PreventCollideEvent>(OnCollide);
    }

    /// <summary>Whether there is nothing here to strike, move or take hold of.</summary>
    public bool IsBodiless(EntityUid uid)
    {
        return TryComp<WGPsionicIntangibleComponent>(uid, out var comp) && !comp.Creature;
    }

    /// <summary>Whether somebody is free to lay a hand on something here, for what it does itself: <see cref="ActionBlockerSystem.CanInteract"/> always says no.</summary>
    public bool CanTouch(EntityUid user, EntityUid uid)
    {
        if (!_blocker.CanConsciouslyPerformAction(user))
            return false;

        var attempt = new InteractionAttemptEvent(user, uid);
        RaiseLocalEvent(user, ref attempt);
        return !attempt.Cancelled;
    }

    /// <summary>A ship that goes over it leaves it where it is.</summary>
    private void OnInit(Entity<WGPsionicIntangibleComponent> ent, ref ComponentInit args)
    {
        if (!ent.Comp.Creature)
            Transform(ent).GridTraversal = false;
    }

    private void OnStartup(Entity<WGPsionicIntangibleComponent> ent, ref ComponentStartup args)
    {
        Lose(ent);
    }

    private void OnParentChanged(Entity<WGPsionicIntangibleComponent> ent, ref EntParentChangedMessage args)
    {
        Lose(ent);
    }

    /// <summary>
    /// Takes it out of every search for what is at a place, which is how an arriving ship crushes, a singularity swallows
    /// and a gunner locks on. A client still finds it, for its menus.
    /// </summary>
    private void Lose(Entity<WGPsionicIntangibleComponent> ent)
    {
        if (_net.IsServer && !ent.Comp.Creature)
            _lookup.RemoveFromEntityTree(ent, Transform(ent));
    }

    /// <summary>Every use of an item, every verb and every timed action asks this first, so nothing can be stuck to it or done to it.</summary>
    private void OnInteractedWith(Entity<WGPsionicIntangibleComponent> ent, ref GettingInteractedWithAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnAttacked(Entity<WGPsionicIntangibleComponent> ent, ref GettingAttackedAttemptEvent args)
    {
        if (!ent.Comp.Creature)
            args.Cancelled = true;
    }

    /// <summary>What would lodge in a creature goes through it: nobody could see it there, not even a charge that was thrown.</summary>
    private void OnCollide(Entity<WGPsionicIntangibleComponent> ent, ref PreventCollideEvent args)
    {
        if (HasComp<EmbeddableProjectileComponent>(args.OtherEntity))
            args.Cancelled = true;
    }
}
