using Content.Shared._WG.Weapons.Ranged.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Server._WG.Weapons.Ranged.Systems;

/// <summary>Scales how far the shots of a gun with <see cref="WGGunStaminaComponent"/> tire whoever they hit.</summary>
public sealed partial class WGGunStaminaSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGGunStaminaComponent, AmmoShotEvent>(OnShot);
    }

    private void OnShot(Entity<WGGunStaminaComponent> ent, ref AmmoShotEvent args)
    {
        foreach (var projectile in args.FiredProjectiles)
        {
            if (TryComp<StaminaDamageOnCollideComponent>(projectile, out var stamina))
                stamina.Damage *= ent.Comp.Modifier;
        }
    }
}
