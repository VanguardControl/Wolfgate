namespace Content.Shared._WG.Weapons.Ranged.Components;

/// <summary>
/// What a gun multiplies the Structural damage of its shots by, in place of its <c>damageModifier</c>. Goes on a gun that
/// should hit people harder or softer without changing what it does to walls and doors. The value is only read, so set it on
/// the prototype.
/// </summary>
[RegisterComponent]
public sealed partial class WGGunStructuralComponent : Component
{
    [DataField(required: true)]
    public float Modifier = 1f;
}
