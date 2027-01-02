using Content.Shared.Movement.Systems;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared._WG.Psionics.Hush;

/// <summary>What a silence that sits wrong does to a body: a slower step and a wider shot. Shared, so the client predicts both.</summary>
public sealed partial class WGPsionicSilencedSystem : EntitySystem
{
    /// <summary>The widest a shaking hand throws a shot, in degrees.</summary>
    private const float MaxAngle = 30f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicSilencedComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<WGPsionicSilencedComponent, GunRefreshModifiersEvent>(OnRefreshGun);
    }

    private void OnRefreshSpeed(Entity<WGPsionicSilencedComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Slow < 1f)
            args.ModifySpeed(Math.Max(0.1f, ent.Comp.Slow));
    }

    private void OnRefreshGun(Entity<WGPsionicSilencedComponent> ent, ref GunRefreshModifiersEvent args)
    {
        if (ent.Comp.Spread <= 1f)
            return;

        var limit = MathHelper.DegreesToRadians(MaxAngle);
        args.MinAngle = Math.Clamp(args.MinAngle * ent.Comp.Spread, 0f, limit);
        args.MaxAngle = Math.Clamp(args.MaxAngle * ent.Comp.Spread, 0f, limit);
        args.AngleIncrease *= ent.Comp.Spread;
    }
}
