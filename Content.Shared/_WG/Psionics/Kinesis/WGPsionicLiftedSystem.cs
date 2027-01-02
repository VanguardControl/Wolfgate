using Content.Shared.ActionBlocker;
using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Events;
using Content.Shared.Pulling.Events;
using Content.Shared.Standing;
using Content.Shared.Throwing;

namespace Content.Shared._WG.Psionics.Kinesis;

/// <summary>A lifted body on both sides: it cannot move, act, fall or be pulled away.</summary>
public sealed partial class WGPsionicLiftedSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicLiftedComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGPsionicLiftedComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGPsionicLiftedComponent, UpdateCanMoveEvent>(OnMove);
        SubscribeLocalEvent<WGPsionicLiftedComponent, InteractionAttemptEvent>(OnInteract);
        SubscribeLocalEvent<WGPsionicLiftedComponent, ChangeDirectionAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicLiftedComponent, DownAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicLiftedComponent, UseAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicLiftedComponent, ThrowAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicLiftedComponent, AttackAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicLiftedComponent, PickupAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicLiftedComponent, IsEquippingAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicLiftedComponent, IsUnequippingAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicLiftedComponent, StartPullAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicLiftedComponent, BeingPulledAttemptEvent>(Block);
    }

    private void OnStartup(Entity<WGPsionicLiftedComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnShutdown(Entity<WGPsionicLiftedComponent> ent, ref ComponentShutdown args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnMove(Entity<WGPsionicLiftedComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnInteract(Entity<WGPsionicLiftedComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void Block(EntityUid uid, WGPsionicLiftedComponent comp, CancellableEntityEventArgs args)
    {
        args.Cancel();
    }
}
