using Content.Shared._NF.Cloning;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;

namespace Content.Server._WG.Moyo;

/// <summary>
/// The Shelf-Born trait: a Moyo from the warm shallows. Ordinary hardsuits don't cook it and running costs no water, and it
/// has no seal against vacuum, no core to charge batteries with and no regrown limbs. A clone keeps the trait, and
/// WGMoyoShelfBornSystem takes the same parts off the clone's fresh body.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoShelfBornComponent : Component, ITransferredByCloning
{
    /// <summary>
    /// Metabolic heat in joules a second, down from 3000. The regulator can shed 2900 of it in a sealed suit, so this
    /// leaves nothing over to cook the body with.
    /// </summary>
    [DataField]
    public float MetabolismHeat = 2000f;

    /// <summary>What vacuum and crushing pressure do to it a second, before their own scaling: as much as to a human.</summary>
    [DataField]
    public DamageSpecifier PressureDamage = new()
    {
        DamageDict = { ["Blunt"] = FixedPoint2.New(0.5f), ["Heat"] = FixedPoint2.New(0.1f) },
    };
}