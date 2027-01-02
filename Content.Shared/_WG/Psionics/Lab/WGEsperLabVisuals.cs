using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Lab;

/// <summary>Appearance keys for the Esper lab's machines and instruments.</summary>
[Serializable, NetSerializable]
public enum WGEsperLabVisuals : byte
{
    /// <summary>Int 0-4: a reservoir's heat, or a survey fork's last reading (0-3).</summary>
    Level,

    /// <summary>Bool: the machine is working (chamber isolating, scanner sweeping, coil live).</summary>
    Active,

    /// <summary><see cref="WGRelaySpin"/> on a relay pad.</summary>
    Spin,

    /// <summary><see cref="WGCradleState"/> on a superposition cradle.</summary>
    Cradle,

    /// <summary>Color: the colour of whoever holds a kinetic balance with Grip. Absent when nobody does.</summary>
    Gripped,
}

/// <summary>Sprite layer keys the lab's visualisers address.</summary>
[Serializable, NetSerializable]
public enum WGEsperLabLayers : byte
{
    Shell,
    Channel,
}

/// <summary>The two halves of a relay pair always read opposite.</summary>
[Serializable, NetSerializable]
public enum WGRelaySpin : byte
{
    Idle,
    Up,
    Down,
}

[Serializable, NetSerializable]
public enum WGCradleState : byte
{
    /// <summary>Nothing undecided.</summary>
    Calm,

    /// <summary>Sealed with the specimen in neither and both.</summary>
    Superposed,

    /// <summary>Last observation found the specimen here.</summary>
    Here,

    /// <summary>Last observation found this cradle empty.</summary>
    Void,
}

/// <summary>A gyroscope on two ceramic points. It spins, in the gripper's colour, while someone holds it with Grip.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGKineticBalanceComponent : Component
{
    /// <summary>Colour the rotor shows at rest.</summary>
    [DataField]
    public Color Idle = Color.FromHex("#6FB6FF");
}
