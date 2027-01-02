using Content.Shared._WG.Wolfmed.Life;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Lab;

[Serializable, NetSerializable]
public enum WGPatientMonitorUiKey : byte
{
    Key,
}

/// <summary>What the monitor's own little screen shows.</summary>
[Serializable, NetSerializable]
public enum WGPatientMonitorVisuals : byte
{
    Screen,
}

/// <summary>The monitor's screen: dark without power, idle with nobody to watch, live with somebody in its bed.</summary>
[Serializable, NetSerializable]
public enum WGPatientMonitorScreen : byte
{
    Dark,
    Idle,
    Live,
}

/// <summary>Where the discipline reading has got to.</summary>
[Serializable, NetSerializable]
public enum WGPatientScan : byte
{
    /// <summary>Nothing to read: the bed is empty, open, dark or cracked, or nobody is alive in it.</summary>
    None,

    /// <summary>Somebody is sealed in and the bed is still listening.</summary>
    Settling,

    /// <summary>There is a reading. A flat one has no single meaning.</summary>
    Read,
}

/// <summary>
/// One bed's patient, as their monitor knows them: what a health analyzer would say, and seven coarse values. Anything the
/// monitor can't tell is null, and nothing in here says whether the patient is an Esper.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGPatientMonitorState : BoundUserInterfaceState
{
    /// <summary>Whether a bed is linked and in reach.</summary>
    public bool Linked;

    /// <summary>How far the bed is, in whole tiles, and which way.</summary>
    public int Steps;

    public Direction Way = Direction.Invalid;

    /// <summary>Whether the canopy is down.</summary>
    public bool Closed;

    /// <summary>Whether the bed's shell is whole and powered.</summary>
    public bool Shielded;

    /// <summary>Whoever is strapped in, as they look from outside.</summary>
    public string? Patient;

    /// <summary>Wolfmed's own vitals, or null for a body it doesn't run.</summary>
    public WolfmedVitalsReport? Vitals;

    /// <summary>Body temperature in kelvin.</summary>
    public float? Temperature;

    public WGPatientScan Scan;

    /// <summary>Goes up whenever the last reading stops being about this patient, so the picture starts again.</summary>
    public int Session;

    /// <summary>One value from 0 to <see cref="WGPatientReading.Top"/> for each discipline, or null.</summary>
    public byte[]? Reading;
}

/// <summary>Asks the monitor to move its bed's canopy. It is the same canopy a hand moves.</summary>
[Serializable, NetSerializable]
public sealed class WGPatientCanopyMessage(bool closed) : BoundUserInterfaceMessage
{
    public readonly bool Closed = closed;
}

/// <summary>Asks the monitor to take the next free bed in reach.</summary>
[Serializable, NetSerializable]
public sealed class WGPatientLinkMessage : BoundUserInterfaceMessage;

/// <summary>Talks whoever is sealed in the bed through their paths. The monitor never says whether they had any.</summary>
[Serializable, NetSerializable]
public sealed class WGPatientGuideMessage : BoundUserInterfaceMessage;
