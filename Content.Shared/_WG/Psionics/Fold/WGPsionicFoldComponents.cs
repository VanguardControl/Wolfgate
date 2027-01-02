using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Psionics.Fold;

/// <summary>A Seam: a thin place a psion pressed into the floor by hand, where their Gate surfaces. Only psions see it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPsionicSeamComponent : Component
{
    /// <summary>Who pressed it.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Psion;

    [DataField, AutoNetworkedField]
    public Color Colour = Color.White;
}

/// <summary>One end of a Gate: a rift anyone can walk through to the other end, until it closes.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGPsionicRiftComponent : Component
{
    [DataField, AutoNetworkedField]
    public TimeSpan Start;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    [DataField, AutoNetworkedField]
    public Color Colour = Color.White;
}

/// <summary>A psion closing someone's Seam by hand.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPsionicCloseSeamDoAfterEvent : SimpleDoAfterEvent;
