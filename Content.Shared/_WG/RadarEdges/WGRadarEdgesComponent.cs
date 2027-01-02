using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RadarEdges;

/// <summary>
/// On a grid: the lines its radar edge markers draw, in grid-local tiles. The markers themselves only reach clients
/// near them, and a radar draws the whole ship.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class WGRadarEdgesComponent : Component
{
    [AutoNetworkedField]
    public List<WGRadarEdge> Edges = new();

    /// <summary>Goes up with every change, so a radar knows to build its outline again.</summary>
    [AutoNetworkedField]
    public int Version;
}

/// <summary>One line a radar draws on a grid.</summary>
[Serializable, NetSerializable]
public readonly record struct WGRadarEdge(Vector2 Begin, Vector2 End);
