using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Psionics.Strain;

/// <summary>Colour bleed: an Esper's own colour in fine veins at their temples. Present only while they are burnt.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGPsionicBleedComponent : Component
{
    /// <summary>The grade of the burn it comes from, 1 to 3.</summary>
    [DataField, AutoNetworkedField]
    public int Grade;

    [DataField, AutoNetworkedField]
    public Color Colour = Color.White;

    /// <summary>Burnt out: the veins have gone grey.</summary>
    [DataField, AutoNetworkedField]
    public bool Ash;
}

/// <summary>Ringing ears: the world is far away for this Esper alone, for a minute or two.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGPsionicRingingComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Start;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;
}
