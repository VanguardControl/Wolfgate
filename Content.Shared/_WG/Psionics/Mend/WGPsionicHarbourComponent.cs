using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Psionics.Mend;

/// <summary>A psion holding a Harbour open: nobody within <see cref="Radius"/> tiles of them dies while it lasts.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGPsionicHarbourComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Radius = 6f;

    [DataField, AutoNetworkedField]
    public Color Colour = WGPsionics.FieldBlue;

    /// <summary>When it opened.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Since;

    /// <summary>The latest it can last.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    /// <summary>When it next looks for who is inside. Server only.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextCheck;

    /// <summary>Everybody it has held so far, who have been told so. Server only.</summary>
    [DataField]
    public HashSet<EntityUid> Told = new();
}
