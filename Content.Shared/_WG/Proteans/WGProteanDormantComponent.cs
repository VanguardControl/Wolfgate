using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// On a collapsed Protean, whose body waits inside its own seed until the seed holds enough mass to rebuild. The
/// entity never changes, so the mind, bank account and records stay on it. The server's
/// <c>WGProteanCollapseSystem</c> adds and removes it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGProteanDormantComponent : Component
{
    /// <summary>The seed this Protean is inside.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid Seed;

    /// <summary>When it collapsed; a lone seed whose player can still return reforms by itself some time after this.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan CollapsedAt;

    /// <summary>Where the body collapsed; a seed lost down a chasm grows back here. Not saved.</summary>
    [ViewVariables]
    public EntityCoordinates CollapsedCoords;

    /// <summary>When the rebuilt body stands up; null while the seed is still short of mass.</summary>
    [DataField, AutoPausedField]
    public TimeSpan? ReformAt;

    /// <summary>When a player was last connected to the body, for the seed's examine line.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan LastSeen;

    /// <summary>Someone was playing it when it collapsed, which tells a departed player from an empty body.</summary>
    [DataField]
    public bool HadMind;

    /// <summary>The granted lurch action.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? LurchAction;
}
