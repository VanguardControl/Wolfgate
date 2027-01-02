using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Lab;

[Serializable, NetSerializable]
public enum WGEsperLabControlUiKey : byte
{
    Key,
}

/// <summary>What the lab's interference generators do to Espers in reach. Ordinary people notice none of it.</summary>
[Serializable, NetSerializable]
public enum WGEsperInterferenceLevel : byte
{
    Off,

    /// <summary>Every power costs one more Hold, and drawing takes twice as long.</summary>
    Dampen,

    /// <summary>Only the shallowest powers work, and nothing can be borrowed.</summary>
    Suppress,

    /// <summary>No powers at all, as inside the closed chamber.</summary>
    Silence,
}

[Serializable, NetSerializable]
public enum WGEsperLabLights : byte
{
    Normal,
    Low,
    Emergency,
    Off,
}

/// <summary>What a detector plate is doing. The numbers are the plate art's levels.</summary>
[Serializable, NetSerializable]
public enum WGEsperPlateState : byte
{
    Idle,
    Armed,
    Recording,
    Interrupted,
}

[Serializable, NetSerializable]
public enum WGEsperTrialKind : byte
{
    /// <summary>Stand still on a plate until the time is up.</summary>
    Stillness,

    /// <summary>Step onto the one live plate. An Esper who is Still can feel it; anyone can guess.</summary>
    BlindPlate,

    /// <summary>Put a power on the marked plate without borrowing for it.</summary>
    ControlledCast,
}

/// <summary>Appearance keys for the console and the machines it runs.</summary>
[Serializable, NetSerializable]
public enum WGEsperLabControlVisuals : byte
{
    /// <summary><see cref="WGEsperConsoleScreen"/>: what the console's screen shows.</summary>
    Screen,

    /// <summary><see cref="WGEsperInterferenceLevel"/> on a generator, Off without power.</summary>
    Interference,

    /// <summary><see cref="WGEsperLabLights"/> on a lamp.</summary>
    Lights,
}

[Serializable, NetSerializable]
public enum WGEsperConsoleScreen : byte
{
    Dead,
    Idle,
    InUse,
}

[Serializable, NetSerializable]
public enum WGEsperLabControlLayers : byte
{
    Keys,
    Stick,
    Screen,
    Aura,
}

/// <summary>What a mark on the console's plan is.</summary>
[Serializable, NetSerializable]
public enum WGEsperLabDevice : byte
{
    Console,
    Generator,
    Plate,
    Door,
    Lamp,
    Coil,
    Subject,
}

/// <summary>One mark on the plan: what it is, where it stands from the console, and its state as a number.</summary>
[Serializable, NetSerializable]
public readonly record struct WGEsperLabMark(WGEsperLabDevice Device, Vector2 At, byte State);

[Serializable, NetSerializable]
public readonly record struct WGEsperLabPerson(NetEntity Entity, string Name);

/// <summary>A trial as it runs. It never says which plate is live, so whoever runs it can't give it away.</summary>
[Serializable, NetSerializable]
public sealed class WGEsperTrialState
{
    public WGEsperTrialKind Kind;
    public string Subject = string.Empty;
    public string Step = string.Empty;
    public int Round;
    public int Rounds;
    public int Hits;

    /// <summary>Seconds left in this round, or of stillness still to go.</summary>
    public float Left;

    public float Total;
}

/// <summary>Everything the console's window shows.</summary>
[Serializable, NetSerializable]
public sealed class WGEsperLabControlState : BoundUserInterfaceState
{
    public WGEsperInterferenceLevel Interference;
    public WGEsperLabLights Lights;
    public int Generators;
    public int GeneratorsLive;
    public int Doors;
    public int DoorsShut;
    public int Lamps;
    public int Plates;
    public int Coils;
    public bool CoilOn;
    public bool HasFloor;
    public bool FloorOn;

    /// <summary>How many the sensor floor feels right now. It doesn't say who, and it isn't always somebody.</summary>
    public int FloorFeels;

    public bool Contained;

    /// <summary>How loud the room is, 0 (silent) to 3 (loud).</summary>
    public int Band;

    public List<WGEsperLabMark> Plan = new();
    public List<WGEsperLabPerson> People = new();
    public NetEntity? Subject;

    /// <summary>The subject's report, in lines ready to show.</summary>
    public List<string> Report = new();

    public WGEsperTrialState? Trial;
    public int Difficulty = 1;
    public List<string> Log = new();
}

[Serializable, NetSerializable]
public sealed class WGEsperLabInterferenceMessage(WGEsperInterferenceLevel level) : BoundUserInterfaceMessage
{
    public readonly WGEsperInterferenceLevel Level = level;
}

[Serializable, NetSerializable]
public sealed class WGEsperLabLightsMessage(WGEsperLabLights lights) : BoundUserInterfaceMessage
{
    public readonly WGEsperLabLights Lights = lights;
}

[Serializable, NetSerializable]
public sealed class WGEsperLabDoorsMessage(bool shut) : BoundUserInterfaceMessage
{
    public readonly bool Shut = shut;
}

[Serializable, NetSerializable]
public sealed class WGEsperLabCoilMessage(bool on) : BoundUserInterfaceMessage
{
    public readonly bool On = on;
}

[Serializable, NetSerializable]
public sealed class WGEsperLabFloorMessage(bool on) : BoundUserInterfaceMessage
{
    public readonly bool On = on;
}

[Serializable, NetSerializable]
public sealed class WGEsperLabContainMessage(bool contain) : BoundUserInterfaceMessage
{
    public readonly bool Contain = contain;
}

[Serializable, NetSerializable]
public sealed class WGEsperLabSubjectMessage(NetEntity? subject) : BoundUserInterfaceMessage
{
    public readonly NetEntity? Subject = subject;
}

/// <summary>Starts a trial on the chosen subject, or stops the one running when <see cref="Kind"/> is null.</summary>
[Serializable, NetSerializable]
public sealed class WGEsperLabTrialMessage(WGEsperTrialKind? kind, int difficulty) : BoundUserInterfaceMessage
{
    public readonly WGEsperTrialKind? Kind = kind;
    public readonly int Difficulty = difficulty;
}

[Serializable, NetSerializable]
public sealed class WGEsperLabPrintMessage : BoundUserInterfaceMessage;
