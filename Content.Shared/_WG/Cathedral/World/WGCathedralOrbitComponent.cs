using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Cathedral.World;

/// <summary>What has become of a chapel.</summary>
[Serializable, NetSerializable]
public enum WGChapelState : byte
{
    Broken,
    Stands,
    Turned,
}

/// <summary>What the Shard's disc shows. Rides each map that draws one: its pocket's, and the sector's while it is up.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGCathedralOrbitComponent : Component
{
    /// <summary>The body's place, which picks it out of the map's planets.</summary>
    [DataField, AutoNetworkedField]
    public Vector2 At;

    /// <summary>The six chapels, in the order of their roads.</summary>
    [DataField, AutoNetworkedField]
    public List<WGChapelState> Chapels = new()
    {
        WGChapelState.Stands, WGChapelState.Stands, WGChapelState.Stands,
        WGChapelState.Stands, WGChapelState.Stands, WGChapelState.Stands,
    };

    /// <summary>How much of each chapel is whole, 0 to 1.</summary>
    [DataField, AutoNetworkedField]
    public List<float> Parts = new() { 1f, 1f, 1f, 1f, 1f, 1f };

    /// <summary>How brightly its outermost ring glows, 0 to 60: one for two filled pews.</summary>
    [DataField, AutoNetworkedField]
    public byte Lamps = 15;

    /// <summary>The bell has been rung against somebody.</summary>
    [DataField, AutoNetworkedField]
    public bool Alarm;

    /// <summary>The feast on which every lamp but the chapels' is out.</summary>
    [DataField, AutoNetworkedField]
    public bool LampsOut;

    /// <summary>The sky is its own pocket's: its song is heard from anywhere in it.</summary>
    [DataField, AutoNetworkedField]
    public bool Home;

    /// <summary>Whether it is sung there now, and whether the bell is rung.</summary>
    [DataField, AutoNetworkedField]
    public bool Sings = true;

    [DataField, AutoNetworkedField]
    public bool Rings = true;

    /// <summary>When it began to come into this sky, and when it begins to go; null where it always hung, or stays.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan? Rose;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan? Goes;

    /// <summary>Whether its steeple burns down, as it does while the world is up, or lights again from the foot.</summary>
    [DataField, AutoNetworkedField]
    public bool Burns;

    /// <summary>When its steeple began to burn down or to light, and when that is done.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan Since;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan Until;
}
