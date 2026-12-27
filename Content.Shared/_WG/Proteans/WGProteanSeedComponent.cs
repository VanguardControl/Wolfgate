using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// The seed, a Protean's one organ. The charge of its <c>BatteryComponent</c> is the Protean's nanomass, so the mass
/// stays with the seed. <see cref="WGProteanSystem"/> cancels EMPs on it, or a pulse would drain the battery in one
/// go; the body takes its own, smaller EMP burn instead. When the Protean collapses the seed drops to the floor with
/// the body inside it, and these fields say how it comes back.
/// </summary>
[RegisterComponent]
public sealed partial class WGProteanSeedComponent : Component
{
    /// <summary>Container that holds the collapsed Protean.</summary>
    public const string BodyContainer = "wg-protean-body";

    /// <summary>The torso slot the seed sits in as an organ.</summary>
    public const string OrganSlot = "seed";

    /// <summary>Mass at which a dormant seed starts rebuilding its body.</summary>
    [DataField]
    public float ReformMass = 40f;

    /// <summary>How far, in tiles, a seed rebuilding by itself draws in slurry.</summary>
    [DataField]
    public float GatherRange = 2f;

    /// <summary>Mass a loose seed draws in a second from slurry within <see cref="GatherRange"/>, up to <see cref="ReformMass"/>.</summary>
    [DataField]
    public float DrawRate = 0.045f;

    /// <summary>Damage a body rebuilt with no more than <see cref="ReformMass"/> stands up with, falling evenly to none at <see cref="WholeMass"/>.</summary>
    [DataField]
    public float ReformDamage = 40f;

    /// <summary>Mass at which a rebuilt body stands up unhurt.</summary>
    [DataField]
    public float WholeMass = 100f;

    /// <summary>How long rebuilding takes once there is enough mass.</summary>
    [DataField]
    public TimeSpan ReformTime = TimeSpan.FromSeconds(40);

    /// <summary>Status effect on a body that has just been rebuilt.</summary>
    [DataField]
    public EntProtoId FreshEffect = "WGStatusEffectProteanFresh";

    /// <summary>How long <see cref="FreshEffect"/> lasts.</summary>
    [DataField]
    public TimeSpan FreshTime = TimeSpan.FromSeconds(7);

    /// <summary>Granted to the player while dormant.</summary>
    [DataField]
    public EntProtoId LurchAction = "ActionWGProteanLurch";

    /// <summary>How far a lurch throws the seed, in tiles.</summary>
    [DataField]
    public float LurchDistance = 1f;

    /// <summary>Speed of a lurch, in tiles a second.</summary>
    [DataField]
    public float LurchSpeed = 2f;
}
