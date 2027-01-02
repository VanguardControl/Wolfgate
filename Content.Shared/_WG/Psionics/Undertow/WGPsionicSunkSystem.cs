using Content.Shared.Emoting;
using Content.Shared.Explosion;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Physics;
using Content.Shared.Pulling.Events;
using Content.Shared.Speech;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Events;

namespace Content.Shared._WG.Psionics.Undertow;

/// <summary>
/// What being sunk means for the body, predicted on both sides: nothing in the world can be touched, and only walls,
/// windows and doors still stand in the way.
/// </summary>
public sealed partial class WGPsionicSunkSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicSunkComponent, InteractionAttemptEvent>(OnInteract);
        SubscribeLocalEvent<WGPsionicSunkComponent, GettingInteractedWithAttemptEvent>(OnInteractedWith);
        SubscribeLocalEvent<WGPsionicSunkComponent, GettingAttackedAttemptEvent>(OnAttacked);
        SubscribeLocalEvent<WGPsionicSunkComponent, AttackAttemptEvent>(OnCancellable);
        SubscribeLocalEvent<WGPsionicSunkComponent, PickupAttemptEvent>(OnCancellable);
        SubscribeLocalEvent<WGPsionicSunkComponent, UseAttemptEvent>(OnCancellable);
        SubscribeLocalEvent<WGPsionicSunkComponent, SpeakAttemptEvent>(OnCancellable);
        SubscribeLocalEvent<WGPsionicSunkComponent, EmoteAttemptEvent>(OnCancellable);
        SubscribeLocalEvent<WGPsionicSunkComponent, StartPullAttemptEvent>(OnCancellable);
        SubscribeLocalEvent<WGPsionicSunkComponent, ShotAttemptedEvent>(OnShoot);
        SubscribeLocalEvent<WGPsionicSunkComponent, BeforeThrowEvent>(OnThrow);
        SubscribeLocalEvent<WGPsionicSunkComponent, PreventCollideEvent>(OnCollide);
        SubscribeLocalEvent<WGPsionicSunkComponent, GetExplosionResistanceEvent>(OnBlast);
    }

    private void OnInteract(Entity<WGPsionicSunkComponent> ent, ref InteractionAttemptEvent args)
    {
        if (args.Target is { } target && target != ent.Owner && !HasComp<WGPsionicSunkComponent>(target))
            args.Cancelled = true;
    }

    private void OnInteractedWith(Entity<WGPsionicSunkComponent> ent, ref GettingInteractedWithAttemptEvent args)
    {
        if (args.Uid != ent.Owner && !HasComp<WGPsionicSunkComponent>(args.Uid))
            args.Cancelled = true;
    }

    private void OnAttacked(Entity<WGPsionicSunkComponent> ent, ref GettingAttackedAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnCancellable(EntityUid uid, WGPsionicSunkComponent comp, CancellableEntityEventArgs args)
    {
        args.Cancel();
    }

    private void OnShoot(Entity<WGPsionicSunkComponent> ent, ref ShotAttemptedEvent args)
    {
        args.Cancel();
    }

    private void OnThrow(Entity<WGPsionicSunkComponent> ent, ref BeforeThrowEvent args)
    {
        args.Cancelled = true;
    }

    /// <summary>Shots, people and loose things pass through; anything anchored and solid does not.</summary>
    private void OnCollide(Entity<WGPsionicSunkComponent> ent, ref PreventCollideEvent args)
    {
        if (args.OtherBody.BodyType == BodyType.Static
            && (args.OtherFixture.CollisionLayer & (int) CollisionGroup.Impassable) != 0)
            return;

        args.Cancelled = true;
    }

    private void OnBlast(Entity<WGPsionicSunkComponent> ent, ref GetExplosionResistanceEvent args)
    {
        args.DamageCoefficient = 0f;
    }
}
