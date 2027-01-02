using Content.Shared._Crescent.SpaceBiomes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Psionics.Undertow;

/// <summary>
/// A psion looking into the Undertow. Sent only to its owner, whose client turns the view over while it is there.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGPsionicLookingComponent : Component
{
    /// <summary>Server only. Cleared with the current Look session.</summary>
    public TimeSpan RadioUntil;
    public EntityUid? RadioMap;

    /// <summary>Only for the server-side readout. Never includes personal pain.</summary>
    public int? Background;
    public EntityUid? SampleMap;
    public TimeSpan SampleUntil;

    public override bool SendOnlyToOwner => true;
}

/// <summary>Someone sunk in the Undertow: half out of the world, and seen only by psion eyes.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGPsionicSunkComponent : Component
{
    /// <summary>The rim psion eyes see round the dark shape.</summary>
    [DataField, AutoNetworkedField]
    public Color Colour = WGPsionics.FieldBlue;

    /// <summary>When they break the surface, once they have chosen to rise.</summary>
    [ViewVariables]
    public TimeSpan? RiseAt;

    /// <summary>Whether they were on the ordinary layer before they sank. Null until they have sunk.</summary>
    [DataField]
    public bool? HadNormal;

    /// <summary>The collision layers taken off each fixture so shots pass through, given back on the way up.</summary>
    [DataField]
    public Dictionary<string, int> Stripped = new();

    [DataField]
    public bool AddedPressureImmunity;

    /// <summary>Tiles walked since the last Hold paid for moving.</summary>
    [ViewVariables]
    public float Moved;

    [ViewVariables]
    public System.Numerics.Vector2 LastPosition;

    [ViewVariables]
    public EntityUid? LastMap;
}

/// <summary>Something in the Undertow and nowhere else. An Esper can see it, and nothing in the world can reach it.</summary>
[RegisterComponent]
public sealed partial class WGPsionicIntangibleComponent : Component
{
    /// <summary>A creature all the same: it goes where it walks and can be fought, but nobody can lay a hand on it.</summary>
    [DataField]
    public bool Creature;
}

/// <summary>The Deep's map. Its presence tells a client that whoever stands there hears nothing.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGPsionicDeepMapComponent : Component
{
    /// <summary>What the arrival banner names the place, in place of uncharted space.</summary>
    public static readonly ProtoId<SpaceBiomePrototype> Biome = "WGBiomePsionicDeep";
}
