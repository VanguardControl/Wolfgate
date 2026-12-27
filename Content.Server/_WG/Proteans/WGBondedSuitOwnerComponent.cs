using Robust.Shared.Network;

namespace Content.Server._WG.Proteans;

/// <summary>The character a bonded suit was bought by: a player and one of their character slots.</summary>
public readonly record struct WGBondedSuitOwner(NetUserId User, int Slot)
{
    /// <summary>
    /// The four-digit serial of their bonded Protean, the same every round: worked out from who they are, as nothing
    /// stores it. Two buyers can share one.
    /// </summary>
    public int Serial
    {
        get
        {
            // FNV-1a, as a hash code isn't the same from one run to the next.
            var hash = 2166136261u;
            foreach (var part in User.UserId.ToByteArray())
            {
                hash = unchecked((hash ^ part) * 16777619u);
            }

            hash = unchecked((hash ^ (uint) Slot) * 16777619u);
            return 1000 + (int) (hash % 9000u);
        }
    }
}

/// <summary>
/// On a bonded harness a loadout brought in: whose purchase it is, null once that character no longer owns it this round,
/// after a lapse or a freeing, and how long each body has worn it. Nothing here is saved with a map.
/// </summary>
[RegisterComponent]
public sealed partial class WGBondedSuitOwnerComponent : Component
{
    [ViewVariables]
    public WGBondedSuitOwner? Buyer;

    /// <summary>Whose it was when its Protean was freed, for staff to put the staple back.</summary>
    [ViewVariables]
    public WGBondedSuitOwner? FreedFrom;

    /// <summary>How long each body wore it before the one wearing it now.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> Worn = new();

    /// <summary>Who wears it now, and since when.</summary>
    [ViewVariables]
    public EntityUid? Wearer;

    [ViewVariables]
    public TimeSpan WornSince;

    /// <summary>The last body to wear it wasn't its buyer's.</summary>
    [ViewVariables]
    public bool Strayed;

    /// <summary>When its buyer last put it back on after someone else had worn it.</summary>
    [ViewVariables]
    public TimeSpan? TakenBack;
}
