using Robust.Shared.Network;

namespace Content.Server._WG.Proteans;

/// <summary>The character a kept suit was bought by: a player and one of their character slots.</summary>
public readonly record struct WGKeptSuitOwner(NetUserId User, int Slot);

/// <summary>
/// On a kept harness a loadout brought in: whose purchase it is. Null once that character no longer owns it this
/// round, after a lapse, a freeing or a newer spawn.
/// </summary>
[RegisterComponent]
public sealed partial class WGKeptSuitOwnerComponent : Component
{
    [ViewVariables]
    public WGKeptSuitOwner? Buyer;
}
