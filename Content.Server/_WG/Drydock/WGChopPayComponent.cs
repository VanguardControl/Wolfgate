using Content.Server._WG.RoundAllowance;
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

    /// <summary>What the hull is priced at for this break, and how much of that its broken tiles have used up.</summary>
    [ViewVariables]
    public int Price;
    [ViewVariables]
    public int Used;

    /// <summary>Thalers the console pays for all of <see cref="Price"/>, and those printed so far.</summary>
    [ViewVariables]
    public int Pay;
    [ViewVariables]
    public int Printed;

    /// <summary>What the round allowance counted for this break; null for a ship a player bought.</summary>
    public WGAllowanceCharge? Charge;

    /// <summary>Whether the sale is in the books already.</summary>
    public bool Settled;
}
