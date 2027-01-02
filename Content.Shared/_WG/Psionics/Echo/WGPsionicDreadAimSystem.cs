using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared._WG.Psionics.Echo;

/// <summary>Dread shakes the aim: guns held by someone under it spread wider. Shared, so the client predicts the same shots.</summary>
public sealed class WGPsionicDreadAimSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicDreadComponent, GunRefreshModifiersEvent>(OnRefresh);
    }

    private void OnRefresh(Entity<WGPsionicDreadComponent> ent, ref GunRefreshModifiersEvent args)
    {
        if (ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        // Even a steady rifle shakes: a floor under the spread before it is widened.
        var limit = (double) MathHelper.DegreesToRadians(ent.Comp.MaxAngle);
        var min = Math.Max(args.MinAngle.Theta, MathHelper.DegreesToRadians(4f));
        var max = Math.Max(args.MaxAngle.Theta, MathHelper.DegreesToRadians(8f));
        args.MinAngle = new Angle(Math.Clamp(min * ent.Comp.Spread, 0d, limit));
        args.MaxAngle = new Angle(Math.Clamp(max * ent.Comp.Spread, 0d, limit));
        args.AngleIncrease = new Angle(args.AngleIncrease.Theta * ent.Comp.Spread);
    }
}
