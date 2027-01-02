using Content.Shared._WG.Psionics.Lab;
using Robust.Shared.Audio;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>
/// The lab's control console. It runs every lab door, lamp, coil, plate and generator on its own grid within reach, so
/// nothing has to be linked by hand.
/// </summary>
[RegisterComponent, Access(typeof(WGEsperLabControlSystem))]
public sealed partial class WGEsperLabControlComponent : Component
{
    /// <summary>Tiles away it finds the lab's machines and people.</summary>
    [DataField]
    public float Range = 14f;

    [DataField]
    public WGEsperInterferenceLevel Interference;

    [DataField]
    public WGEsperLabLights Lights;

    /// <summary>Whether the sensor floor in reach lights under Espers.</summary>
    [DataField]
    public bool Floor = true;

    [DataField]
    public SoundSpecifier PrintSound = new SoundPathSpecifier("/Audio/Machines/printer.ogg");

    [DataField]
    public SoundSpecifier ContainSound = new SoundPathSpecifier("/Audio/Machines/high_tech_confirm.ogg");

    /// <summary>What containment changed, to put back when it is lifted.</summary>
    public (WGEsperInterferenceLevel Interference, WGEsperLabLights Lights, bool Shut)? Before;

    public EntityUid? Subject;
    public int Difficulty = 1;
    public WGEsperTrial? Trial;
    public TimeSpan NextPrint;
    public readonly List<string> Log = new();
    public readonly List<(EntityUid Subject, string Result)> Results = new();

    /// <summary>Who has the register open here: which file, and the names they are looking for.</summary>
    public readonly Dictionary<EntityUid, (int File, string Search)> Readers = new();
}

/// <summary>One trial, from the first plate to the result.</summary>
public sealed class WGEsperTrial
{
    public WGEsperTrialKind Kind;
    public EntityUid Subject;

    /// <summary>Whoever began it at the console.</summary>
    public EntityUid? Operator;
    public string Name = string.Empty;
    public int Difficulty;
    public int Round = 1;
    public int Rounds = 1;
    public int Hits;

    /// <summary>The live or marked plate this round.</summary>
    public EntityUid? Plate;

    /// <summary>The plate the subject is standing on, and where on the grid and since when.</summary>
    public EntityUid? On;
    public System.Numerics.Vector2 At;
    public float Held;

    /// <summary>Set between rounds: the next one starts once the subject is off the plates.</summary>
    public bool Resting;

    public TimeSpan Ends;
    public TimeSpan NextHint;
}

/// <summary>A detector plate in the lab floor. It logs powers used on or over it, and trials are run on it.</summary>
[RegisterComponent]
public sealed partial class WGEsperTestPlateComponent : Component
{
    /// <summary>How far from its middle, in tiles, it still feels a power.</summary>
    [DataField]
    public float Reach = 0.75f;

    public WGEsperPlateState State;

    /// <summary>When it goes back to waiting after showing a result.</summary>
    public TimeSpan? Until;
}

/// <summary>A door the lab console opens and shuts.</summary>
[RegisterComponent]
public sealed partial class WGEsperLabDoorComponent : Component;

/// <summary>A lamp the lab console dims and colours.</summary>
[RegisterComponent]
public sealed partial class WGEsperLabLampComponent : Component
{
    [DataField]
    public Color Normal = Color.FromHex("#E1D8FF");

    [DataField]
    public Color Low = Color.FromHex("#7A6BD6");

    [DataField]
    public Color Emergency = Color.FromHex("#FF9A4A");

    [DataField]
    public float Energy = 2.6f;

    [DataField]
    public float LowEnergy = 0.9f;
}
