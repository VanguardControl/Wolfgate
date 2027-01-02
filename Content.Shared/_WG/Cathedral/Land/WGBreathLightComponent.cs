using Content.Shared._WG.Cathedral.Strange;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Land;

/// <summary>A light from below: it comes up as the Shard opens and is out while it is shut. Each client works it out.</summary>
[RegisterComponent]
public sealed partial class WGBreathLightComponent : Component
{
    /// <summary>The light's energy with the world wide open.</summary>
    [DataField]
    public float Energy = 1.5f;
}

/// <summary>A lamp by the Shard's roads. Anybody can put it out, and its light has a wedge missing where the steeple's shadow lies.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGHandLampComponent : Component
{
    /// <summary>It was put out.</summary>
    [DataField, AutoNetworkedField]
    public bool Out;

    /// <summary>Its glass is gone, and no flame will light it.</summary>
    [ViewVariables]
    public bool Broken;

    /// <summary>On a client: it is drawn dark now.</summary>
    [ViewVariables]
    public bool Dark;

    /// <summary>Whether the lamp on a tile is one of every three that run off the cell of some lost ship. By the road that repeats it is as its copies are.</summary>
    public static bool OnACell(Vector2i at, WGCathedralLayerComponent layer)
    {
        at = WGLongRoad.Source(at, layer.Centre, layer.LongRoad);
        return ((at.X * 5 + at.Y * 11) % 3 + 3) % 3 == 0;
    }
}

/// <summary>Raised on a road lamp once somebody has turned it down, or held a flame to it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGTurnLampDoAfterEvent : SimpleDoAfterEvent;

/// <summary>A rack of recorders in the crypts: each client draws the little lights on it.</summary>
[RegisterComponent]
public sealed partial class WGCryptShelfComponent : Component;
