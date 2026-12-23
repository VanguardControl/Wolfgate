using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.DockingTube;

/// <summary>What a docking tube is doing.</summary>
public enum WGDockingTubeState : byte
{
    /// <summary>In its housing.</summary>
    Stowed,

    /// <summary>Going out a tile at a time, open to space.</summary>
    Extending,

    /// <summary>Out and closed by its port, taking on air.</summary>
    Filling,

    /// <summary>Out, with its hatch free to open.</summary>
    Out,

    /// <summary>Coming in a tile at a time.</summary>
    Retracting,
}

/// <summary>
/// The housing of a docking tube: a hatch in the hull that runs a short, fragile passage with a docking port at its end
/// straight out from the ship.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGDockingTubeComponent : Component
{
    /// <summary>Most tiles it reaches, the one with the port included.</summary>
    [DataField]
    public int Reach = 4;

    /// <summary>Time to run out or take in one tile.</summary>
    [DataField]
    public TimeSpan StepTime = TimeSpan.FromSeconds(1);

    /// <summary>Time between two pulses of air into the passage.</summary>
    [DataField]
    public TimeSpan FillTime = TimeSpan.FromSeconds(0.5);

    /// <summary>Most pulses of air it takes before the hatch is freed with what there is.</summary>
    [DataField]
    public int FillPulses = 20;

    /// <summary>Pressure the passage is filled to, in kPa.</summary>
    [DataField]
    public float FillPressure = Atmospherics.OneAtmosphere;

    /// <summary>Time between two looks at the load on a docked passage.</summary>
    [DataField]
    public TimeSpan WatchTime = TimeSpan.FromSeconds(0.5);

    /// <summary>Time after docking before the load counts, while the two ships settle.</summary>
    [DataField]
    public TimeSpan DockGrace = TimeSpan.FromSeconds(5);

    /// <summary>Pull between the docked ships that tears the passage, in newtons.</summary>
    [DataField]
    public float TearForce = 400f;

    /// <summary>
    /// Turn of one docked ship against the other, from how they came to rest, that tears the passage of a small ship, in
    /// degrees. A larger ship is given more: see <see cref="DockSpin"/>.
    /// </summary>
    [DataField]
    public float TearAngle = 6f;

    /// <summary>
    /// Spin a ship may still have when it docks without tearing the passage, in degrees a second. The dock's spring is
    /// weak against a large hull, so the same leftover spin swings one much further than a small shuttle.
    /// </summary>
    [DataField]
    public float DockSpin = 3f;

    /// <summary>
    /// How far the dock's rest follows the two hulls from one look to the next, in degrees. Large ships docked askew take
    /// a minute to press flush, and would load the dock until it tore if its rest stayed where they first lay.
    /// </summary>
    [DataField]
    public float EaseAngle = 0.25f;

    /// <summary>Most turn any ship is allowed, in degrees.</summary>
    [DataField]
    public float MaxTearAngle = 45f;

    /// <summary>Time to weld a torn passage back in.</summary>
    [DataField]
    public TimeSpan RepairTime = TimeSpan.FromSeconds(10);

    /// <summary>Welding fuel that takes.</summary>
    [DataField]
    public float RepairFuel = 15f;

    [DataField]
    public EntProtoId Section = "WGDockingTubeSection";

    [DataField]
    public EntProtoId Port = "WGDockingTubePort";

    [DataField]
    public ProtoId<SinkPortPrototype> ExtendPort = "On";

    [DataField]
    public ProtoId<SinkPortPrototype> RetractPort = "Off";

    [DataField]
    public ProtoId<SinkPortPrototype> TogglePort = "Toggle";

    [DataField]
    public SoundSpecifier StepSound = new SoundPathSpecifier("/Audio/Misc/zip.ogg", AudioParams.Default.WithVolume(-4f));

    [DataField]
    public SoundSpecifier DenySound = new SoundPathSpecifier("/Audio/Machines/airlock_deny.ogg");

    [DataField]
    public SoundSpecifier TearSound = new SoundPathSpecifier("/Audio/Items/snap.ogg", AudioParams.Default.WithVolume(4f));

    /// <summary>Whether the passage is torn and has to be welded back in first.</summary>
    [DataField]
    public bool Torn;

    /// <summary>Air taken back out of the passage, kept for the next time it goes out.</summary>
    [DataField]
    public GasMixture Reserve = new(Atmospherics.CellVolume);

    // The rest isn't saved: the passage is taken in before its ship is.

    [ViewVariables]
    public WGDockingTubeState State = WGDockingTubeState.Stowed;

    /// <summary>The passage's walls, one entity a tile, nearest the hatch first.</summary>
    [ViewVariables]
    public List<EntityUid> Sections = new();

    /// <summary>The docking port on the last tile, once it is fitted.</summary>
    [ViewVariables]
    public EntityUid? FittedPort;

    /// <summary>Pulses of air left before the hatch is freed.</summary>
    [ViewVariables]
    public int PulsesLeft;

    /// <summary>Hull tiles that stood beside the passage when it was finished. More of them means someone built onto it.</summary>
    [ViewVariables]
    public int HullBeside;

    /// <summary>Whether the dock has been set to rest as the two ships came to lie, after <see cref="DockGrace"/>.</summary>
    [ViewVariables]
    public bool Settled;

    /// <summary>Whether the last look found it overloaded. A second one in a row tears it.</summary>
    [ViewVariables]
    public bool Strained;

    [AutoPausedField]
    public TimeSpan NextStep;

    /// <summary>When the load on a newly docked port starts to count.</summary>
    [AutoPausedField]
    public TimeSpan WatchFrom;
}
