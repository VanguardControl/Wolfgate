using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cathedral.Steeple;

/// <summary>On whoever sits in the ninth seat: what is painted along the quay they see from it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGHarbourSightComponent : Component
{
    /// <summary>The most ships that lie there, beside the berth that is free.</summary>
    public const int Berths = 8;

    /// <summary>Ships that were lost this round, the newest first.</summary>
    [DataField, AutoNetworkedField]
    public List<string> Ships = new();

    /// <summary>What is written at the berth that is free: the ship they came by, or their own name.</summary>
    [DataField, AutoNetworkedField]
    public string Yours = string.Empty;

    /// <summary>Since when they have sat there.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Since;

    /// <inheritdoc/>
    public override bool SendOnlyToOwner => true;

    /// <summary>Which berth one of the ships lies at, counted from the free one: the newest beside it, and the others by turns to either side.</summary>
    public static int Berth(int ship)
    {
        return (ship / 2 + 1) * (ship % 2 == 0 ? 1 : -1);
    }
}
