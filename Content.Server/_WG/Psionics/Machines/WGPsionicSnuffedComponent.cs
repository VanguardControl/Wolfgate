using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Machines;

/// <summary>A machine whose power has been killed. Whatever was turned off comes back when the time is up or this is removed.</summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(WGPsionicMachinesSystem))]
public sealed partial class WGPsionicSnuffedComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    /// <summary>What was turned off, and so what to bring back.</summary>
    [DataField]
    public WGPsionicDeadParts Parts;

    /// <summary>What the abilities of a body still had to wait for when an augment in it was turned off.</summary>
    [ViewVariables]
    public Dictionary<string, TimeSpan>? Cooldowns;
}

/// <summary>The parts of a machine that can be killed.</summary>
[Flags]
public enum WGPsionicDeadParts : byte
{
    None = 0,
    /// <summary>Its power receiver: lights, doors, consoles, turrets, thrusters, shields.</summary>
    Receiver = 1 << 0,
    Camera = 1 << 1,
    /// <summary>Sends and hears nothing.</summary>
    Radio = 1 << 2,
    /// <summary>An augment: a cybernetic limb or organ, or what is fitted in a limb.</summary>
    Implant = 1 << 3,
}
