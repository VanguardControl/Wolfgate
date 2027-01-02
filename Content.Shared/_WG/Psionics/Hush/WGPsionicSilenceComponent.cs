using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Psionics.Hush;

/// <summary>
/// A silence standing in the world: Stillwater's bubble, or Dead Air. Nothing inside it makes a sound, nothing inside
/// it is heard, and a psion inside it draws as if sunk.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGPsionicSilenceComponent : Component
{
    /// <summary>How far it reaches from its centre, in tiles.</summary>
    [DataField, AutoNetworkedField]
    public float Radius = 1.5f;

    /// <summary>The colour of the psion who made it.</summary>
    [DataField, AutoNetworkedField]
    public Color Colour = WGPsionics.FieldBlue;

    /// <summary>When it lifts.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    /// <summary>How long it was made to last.</summary>
    [DataField, AutoNetworkedField]
    public float Seconds = 15f;

    /// <summary>Shots and blasts it has taken.</summary>
    [DataField, AutoNetworkedField]
    public int Cracks;

    /// <summary>Cracks that shatter it. 0 never cracks.</summary>
    [DataField, AutoNetworkedField]
    public int MaxCracks;

    // Server only from here.

    /// <summary>Nothing reaches those inside, not even what a machine puts through the hull. Dead Air.</summary>
    [DataField]
    public bool Total;

    /// <summary>It sits wrong with everyone inside who is not a psion: they are slowed and their aim shakes.</summary>
    [DataField]
    public bool Wrong;

    /// <summary>What the walk and run of those it sits wrong with are multiplied by.</summary>
    [DataField]
    public float Slow = 0.75f;

    /// <summary>What the spread of their guns is multiplied by.</summary>
    [DataField]
    public float Spread = 2.5f;

    /// <summary>How loud the rush is as it lifts, when everything that was missed arrives at once. 0 for none.</summary>
    [DataField]
    public float Rush;

    /// <summary>What those inside are told when it lifts, and when it shatters.</summary>
    [DataField]
    public LocId? Lifted;

    [DataField]
    public LocId? Shattered;

    /// <summary>The psion who made it.</summary>
    [DataField]
    public EntityUid? Psion;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextCheck;

    /// <summary>Everyone it has held, so they can be told when it goes.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Inside = new();
}
