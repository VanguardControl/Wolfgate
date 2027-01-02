using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Psionics.Hush;

/// <summary>
/// Someone standing in a silence. Sent only to them: their client turns everything they hear off while it is there.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGPsionicSilencedComponent : Component
{
    public override bool SendOnlyToOwner => true;

    /// <summary>What their walk and run are multiplied by. 1 leaves them alone.</summary>
    [DataField, AutoNetworkedField]
    public float Slow = 1f;

    /// <summary>What the spread of any gun they hold is multiplied by. 1 is steady.</summary>
    [DataField, AutoNetworkedField]
    public float Spread = 1f;

    // Server only from here.

    /// <summary>Taken away again unless a silence has renewed it by then.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    /// <summary>The slowing and the shaking stop unless a silence has renewed them by then.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan WrongUntil;

    /// <summary>The silence took their hearing, rather than something that had it already, and gives it back.</summary>
    [DataField]
    public bool Deafened;
}
