using Content.Shared.Alert;
using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// Tuning and state for a Protean's nanomass. The mass itself is not stored here: it is the charge of the seed
/// organ's battery (<see cref="WGProteanSeedComponent"/>), so it stays with the seed. The server's
/// <c>WGNanomassSystem</c> spends and refills it; <see cref="WGProteanSystem"/> applies the thin slowdown on both sides.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class WGNanomassComponent : Component
{
    /// <summary>
    /// Mass is below <see cref="ThinThreshold"/>. Set by the server and networked so the client predicts the
    /// <see cref="ThinSpeed"/> slowdown. The harness PR also switches plates and modules off while it is set.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Thin;

    /// <summary>
    /// Lying as a puddle, which divides upkeep by <see cref="PooledUpkeepDivisor"/>. Nothing sets it yet; the
    /// forms PR does, and tests set it by hand.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Pooled;

    /// <summary>Mass in steps of <see cref="GirthStep"/>, networked so everyone sees a hungry Protean shrink.</summary>
    [DataField, AutoNetworkedField]
    public byte Girth = 15;

    /// <summary>Mass in one step of <see cref="Girth"/>.</summary>
    public const float GirthStep = 5f;

    /// <summary>Mass spent per second while gathered. 0.05 empties a full body in about 33 minutes.</summary>
    [DataField]
    public float Upkeep = 0.05f;

    /// <summary>Upkeep is divided by this while pooled.</summary>
    [DataField]
    public float PooledUpkeepDivisor = 16f;

    /// <summary>Below this much mass the Protean runs thin.</summary>
    [DataField]
    public float ThinThreshold = 5f;

    /// <summary>Walk and sprint multiplier while thin.</summary>
    [DataField]
    public float ThinSpeed = 0.7f;

    /// <summary>Healing runs only above this much mass.</summary>
    [DataField]
    public float HealThreshold = 30f;

    /// <summary>Mass is below <see cref="HealThreshold"/>; the Protean is told once, as it falls below.</summary>
    [DataField]
    public bool CannotHeal;

    /// <summary>Healing waits this long after the last hit.</summary>
    [DataField]
    public TimeSpan HealDelay = TimeSpan.FromSeconds(30);

    /// <summary>Damage healed per second.</summary>
    [DataField]
    public float HealRate = 1f;

    /// <summary>Mass spent per point of damage healed.</summary>
    [DataField]
    public float HealCost = 0.2f;

    /// <summary>How long each bite takes when the Protean absorbs something itself.</summary>
    [DataField]
    public TimeSpan AbsorbDelay = TimeSpan.FromSeconds(1);

    /// <summary>Mass a bite takes of something the Protean absorbs itself. It keeps biting until full.</summary>
    [DataField]
    public float AbsorbBite = 25f;

    /// <summary>How long someone else takes to feed the Protean, as long as force-feeding a drink.</summary>
    [DataField]
    public TimeSpan FeedDelay = TimeSpan.FromSeconds(3);

    /// <summary>Damage a feeding adds to <see cref="Digesting"/>, healed over the following seconds.</summary>
    [DataField]
    public float FedHeal = 20f;

    /// <summary>Most healing feedings can bank in <see cref="Digesting"/>.</summary>
    [DataField]
    public float DigestMax = 40f;

    /// <summary>Damage healed per second from <see cref="Digesting"/> once the ramp is done.</summary>
    [DataField]
    public float DigestRate = 2f;

    /// <summary>How long digestion takes to reach <see cref="DigestRate"/>. A hit starts the ramp over.</summary>
    [DataField]
    public TimeSpan DigestRamp = TimeSpan.FromSeconds(10);

    /// <summary>Healing still owed from being fed.</summary>
    [DataField]
    public float Digesting;

    /// <summary>When the current digestion ramp started.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan DigestStart;

    /// <summary>Mass one share gives another Protean, at most.</summary>
    [DataField]
    public float ShareAmount = 10f;

    /// <summary>Mass a Protean keeps for itself when sharing; it won't give below this.</summary>
    [DataField]
    public float ShareReserve = 15f;

    /// <summary>How long sharing mass takes.</summary>
    [DataField]
    public TimeSpan ShareDelay = TimeSpan.FromSeconds(3);

    /// <summary>Healing the receiver digests for each point of mass it is given.</summary>
    [DataField]
    public float ShareHealPerMass = 1f;
    /// <summary>Mass one food item gives: a trace, as a Protean eats for the taste.</summary>
    [DataField]
    public float FoodMass = 0.5f;

    /// <summary>Mass shed as slurry per point of damage taken.</summary>
    [DataField]
    public float SlurryPerDamage = 0.3f;

    /// <summary>Spawned to carry shed mass when no slurry lies on the spot already.</summary>
    [DataField]
    public EntProtoId SlurryPrototype = "WGProteanSlurry";

    /// <summary>How long after its last hit the Protean can take slurry back, so a shot one leaves a trail.</summary>
    [DataField]
    public TimeSpan ReclaimDelay = TimeSpan.FromSeconds(5);

    /// <summary>The line for taking slurry back shows at most this often.</summary>
    [DataField]
    public TimeSpan ReclaimPopupInterval = TimeSpan.FromSeconds(5);

    /// <summary>When the line for taking slurry back may next show.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextReclaimPopup;

    /// <summary>How long the sound of absorbing runs, over bites that follow each other.</summary>
    [DataField]
    public TimeSpan AbsorbSoundTime = TimeSpan.FromSeconds(2);

    /// <summary>When absorbing may next make its sound.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextAbsorbSound;

    /// <summary>Mass burnt by a heavy EMP.</summary>
    [DataField]
    public float EmpHeavyBurn = 10f;

    /// <summary>Mass burnt by a light EMP.</summary>
    [DataField]
    public float EmpLightBurn = 5f;

    /// <summary>An EMP draining at least this many joules counts as heavy.</summary>
    [DataField]
    public float EmpHeavyEnergy = 1_000_000f;

    /// <summary>How long an EMP knocks the Protean down.</summary>
    [DataField]
    public TimeSpan EmpStagger = TimeSpan.FromSeconds(2);

    /// <summary>The materials the Protean can absorb, what each yields and the trace each leaves.</summary>
    [DataField]
    public ProtoId<WGProteanDietPrototype> Diet = "WGProtean";

    /// <summary>
    /// Items refused as owned (<c>wg-protean-absorb-refuse-owned</c>): keys, IDs, money and the like. Paid augments are
    /// refused in code as well.
    /// </summary>
    [DataField]
    public EntityWhitelist? AbsorbBlacklist;

    /// <summary>The nanomass alert, severity 0 to 10 by mass over capacity; hidden while thin.</summary>
    [DataField]
    public ProtoId<AlertPrototype> MassAlert = "WGProteanMass";

    /// <summary>Shown in place of <see cref="MassAlert"/> while thin.</summary>
    [DataField]
    public ProtoId<AlertPrototype> ThinAlert = "WGProteanMassLow";

    /// <summary>The same figure on whoever wears the Protean, whose suit shows no power of its own.</summary>
    [DataField]
    public ProtoId<AlertPrototype> SuitAlert = "WGProteanSuitMass";

    /// <summary>Who is shown <see cref="SuitAlert"/> now.</summary>
    [ViewVariables]
    public EntityUid? SuitGaugeOn;

    /// <summary>Shown while any trace that has a name runs; its description lists them.</summary>
    [DataField]
    public ProtoId<AlertPrototype> TraceAlert = "WGProteanTraces";

    /// <summary>When the Protean was last hurt; healing waits <see cref="HealDelay"/> after it.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan LastHit;

    /// <summary>When the server next runs upkeep and healing.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;

    /// <summary>How often upkeep and healing run; each run covers the whole interval.</summary>
    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);
}
