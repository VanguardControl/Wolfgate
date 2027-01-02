using Robust.Shared.GameStates;

namespace Content.Shared._WG.Psionics.Lab;

/// <summary>
/// Perhaps, the lab's cat. Left alone somewhere quiet she is in two places at once, until somebody touches either of her.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGEsperLabCatComponent : Component
{
    /// <summary>The other place she is, if there are two.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Other;

    /// <summary>This is the second place, made when she was left alone. It is gone once she has been one or the other.</summary>
    [DataField, AutoNetworkedField]
    public bool Echo;

    /// <summary>Seconds nobody has to be near, in the quiet, before she is in two places.</summary>
    [DataField]
    public float LonelySeconds = 15f;

    /// <summary>How near, in tiles, counts as company.</summary>
    [DataField]
    public float Company = 2.5f;

    /// <summary>Tiles apart the two of her start, at most.</summary>
    [DataField]
    public int Reach = 6;

    /// <summary>Further apart than this and she is only where she was.</summary>
    [DataField]
    public float Furthest = 14f;

    /// <summary>Seconds she has been left alone.</summary>
    public float Alone;

    /// <summary>When she can next turn out to have been somewhere else.</summary>
    public TimeSpan NextDodge;
}
