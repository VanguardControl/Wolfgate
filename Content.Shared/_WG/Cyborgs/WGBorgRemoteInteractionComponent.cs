using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cyborgs;

/// <summary>
/// Allows a cyborg to work electrical machinery from a distance, as silicon can in SS13.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGBorgRemoteInteractionComponent : Component
{
    /// <summary>The wireless control range in tiles, matching SS13's silicon interaction range.</summary>
    [DataField]
    public float Range = 7f;

    /// <summary>Whether a wall or other obstruction blocks the wireless link.</summary>
    [DataField]
    public bool RequiresLineOfSight = true;

    /// <summary>Whether machinery on another ship must obey that ship's access rules.</summary>
    [DataField]
    public bool RespectShipAccess = true;

    /// <summary>Alias for <see cref="Range"/>.</summary>
    public float InteractionRange
    {
        get => Range;
        set => Range = value;
    }
}
