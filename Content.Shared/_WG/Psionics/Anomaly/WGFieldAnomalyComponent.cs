using System.Numerics;

namespace Content.Shared._WG.Psionics.Anomaly;

/// <summary>The anomaly: one vast dark shape on a sector map, seen only by psion eyes. Moved by the server alone.</summary>
[RegisterComponent]
public sealed partial class WGFieldAnomalyComponent : Component
{
    /// <summary>Where it is drifting to.</summary>
    [ViewVariables]
    public Vector2? Target;

    /// <summary>Set by a storyteller: it goes to <see cref="Target"/> and stays there.</summary>
    [ViewVariables]
    public bool Held;

    /// <summary>On its way by underneath a shrine, and not to be turned from it.</summary>
    [ViewVariables]
    public bool Passing;

    /// <summary>The way it is facing and moving.</summary>
    [ViewVariables]
    public Angle Heading;

    /// <summary>The psions it has already pressed on this approach.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Pressed = new();
}
