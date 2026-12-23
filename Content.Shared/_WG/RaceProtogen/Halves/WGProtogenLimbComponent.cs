using Content.Shared._Onyx.Wounds;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceProtogen.Halves;

/// <summary>
/// A machine limb its owner was born with. It hurts about as much as flesh would and seldom less, leaves a bleeding stump, and doesn't
/// count as cyberware somebody fitted.
/// </summary>
[RegisterComponent]
public sealed partial class WGProtogenLimbComponent : Component
{
    /// <summary>
    /// The pain that stays for each point of damage in the limb. Set from the wounds of a flesh limb and what a hard hit
    /// adds to them: a dislocation from 18 blunt or a fall of 10, a cut tendon from 16 slash, a lodged round.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<DamageTypePrototype>, float> FleshPain = new()
    {
        ["Blunt"] = 1.6f,
        ["Slash"] = 1.2f,
        ["Piercing"] = 1.1f,
        ["Heat"] = 1.2f,
        ["Cold"] = 1.2f,
        ["Caustic"] = 1.2f,
    };

    /// <summary>Less damage of a type than this stops hurting, as a scratch does.</summary>
    [DataField]
    public FixedPoint2 PainFrom = 10;

    /// <summary>The pain of a frame that breaks, by how badly.</summary>
    [DataField]
    public Dictionary<FractureGrade, FixedPoint2> BreakPain = new()
    {
        [FractureGrade.Hairline] = 4,
        [FractureGrade.Simple] = 10,
        [FractureGrade.Displaced] = 21,
        [FractureGrade.Comminuted] = 36,
    };
}
