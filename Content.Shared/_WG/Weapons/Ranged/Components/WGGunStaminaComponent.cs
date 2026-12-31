namespace Content.Shared._WG.Weapons.Ranged.Components;

/// <summary>
/// Multiplies the stamina damage of the projectiles a gun fires, as the gun's own <c>damageModifier</c> does their wounds.
/// Goes on a gun whose rubber or disabler rounds would end a fight too soon or too late. The value is only read, so set it
/// on the prototype.
/// </summary>
[RegisterComponent]
public sealed partial class WGGunStaminaComponent : Component
{
    [DataField(required: true)]
    public float Modifier = 1f;
}
