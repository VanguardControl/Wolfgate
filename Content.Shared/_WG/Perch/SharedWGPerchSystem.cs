using Content.Shared.ActionBlocker;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Shared._WG.Perch;

/// <summary>What someone sitting on a perch can't do, and what passes them and their perch by.</summary>
public abstract partial class SharedWGPerchSystem : EntitySystem
{
    [Dependency] protected ActionBlockerSystem Blocker = default!;
    [Dependency] protected SharedPhysicsSystem Physics = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPerchedComponent, ComponentStartup>(OnPerched);
        SubscribeLocalEvent<WGPerchedComponent, ComponentShutdown>(OnPerchedShutdown);
        SubscribeLocalEvent<WGPerchedComponent, UpdateCanMoveEvent>(OnCanMove);
        SubscribeLocalEvent<WGPerchedComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<WGPerchedComponent, ThrowAttemptEvent>(OnThrow);
        SubscribeLocalEvent<WGPerchedComponent, ShotAttemptedEvent>(OnShoot);
        SubscribeLocalEvent<WGPerchedComponent, PreventCollideEvent>(OnCollide);
        SubscribeLocalEvent<WGPerchedComponent, AttemptMobCollideEvent>(OnMobCollide);
        SubscribeLocalEvent<WGPerchedComponent, AttemptMobTargetCollideEvent>(OnMobTargetCollide);
        SubscribeLocalEvent<WGPerchTakenComponent, PreventCollideEvent>(OnSpotCollide);
    }

    private void OnPerched(Entity<WGPerchedComponent> ent, ref ComponentStartup args)
    {
        Refresh(ent);
    }

    private void OnPerchedShutdown(Entity<WGPerchedComponent> ent, ref ComponentShutdown args)
    {
        Leaving(ent);
        if (!TerminatingOrDeleted(ent))
            Refresh(ent);
    }

    /// <summary>Called as someone stops sitting, for whatever reason.</summary>
    protected virtual void Leaving(Entity<WGPerchedComponent> ent)
    {
    }

    private void Refresh(EntityUid uid)
    {
        Blocker.UpdateCanMove(uid);
        Physics.RegenerateContacts(uid);
    }

    private void OnCanMove(Entity<WGPerchedComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnAttack(Entity<WGPerchedComponent> ent, ref AttackAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnThrow(Entity<WGPerchedComponent> ent, ref ThrowAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnShoot(Entity<WGPerchedComponent> ent, ref ShotAttemptedEvent args)
    {
        if (CompOrNull<WGPercherComponent>(ent)?.Guns != WGPerchGuns.OneHanded || HasComp<WieldableComponent>(args.Used))
            args.Cancel();
    }

    /// <summary>Nothing solid pushes a sitter off, least of all the perch. Shots and thrown things still hit.</summary>
    private void OnCollide(Entity<WGPerchedComponent> ent, ref PreventCollideEvent args)
    {
        if (args.OurFixture.Hard && args.OtherFixture.Hard && !HasComp<ProjectileComponent>(args.OtherEntity))
            args.Cancelled = true;
    }

    private void OnMobCollide(Entity<WGPerchedComponent> ent, ref AttemptMobCollideEvent args)
    {
        args.Cancelled = true;
    }

    private void OnMobTargetCollide(Entity<WGPerchedComponent> ent, ref AttemptMobTargetCollideEvent args)
    {
        args.Cancelled = true;
    }

    /// <summary>Furniture doesn't catch what is thrown at whoever sits on it.</summary>
    private void OnSpotCollide(Entity<WGPerchTakenComponent> ent, ref PreventCollideEvent args)
    {
        if (HasComp<ThrownItemComponent>(args.OtherEntity) && HasComp<ItemComponent>(args.OtherEntity) && HasComp<WGPerchSpotComponent>(ent))
            args.Cancelled = true;
    }
}
