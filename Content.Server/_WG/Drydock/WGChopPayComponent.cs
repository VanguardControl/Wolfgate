using Robust.Shared.Network;

namespace Content.Server._WG.Drydock;

/// <summary>
/// What a chop-shop console prints for the break it is on, and who it is for. It goes when the break ends, however it
/// ends, and the sale is written to the books then.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGChopPayComponent : Component
{
    /// <summary>The player who started the break, and the character slot they were playing.</summary>
    [ViewVariables]
    public NetUserId? User;
    [ViewVariables]
    public int? Slot;

    /// <summary>The hull's name, for the books.</summary>
    [ViewVariables]
    public string Ship = string.Empty;

    /// <summary>Whether a player bought the ship, whose price the round allowance doesn't limit.</summary>
    [ViewVariables]
    public bool Bought;

    /// <summary>How much of the hull's price its broken tiles have used up.</summary>
    [ViewVariables]
    public int Used;

    /// <summary>What the round allowance leaves of that with its fraction, and the thalers printed for it.</summary>
    [ViewVariables]
    public double Pay;
    [ViewVariables]
    public int Printed;

    /// <summary>Whether the sale is in the books already.</summary>
    public bool Settled;
}
