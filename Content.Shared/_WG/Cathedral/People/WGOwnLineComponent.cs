using Content.Shared._WG.RoundSetup;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cathedral.People;

/// <summary>On a visitor to the Shard: the line of its timetable that is kept for them, which nobody walks. Sent only to them.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGOwnLineComponent : Component
{
    public override bool SendOnlyToOwner => true;

    /// <summary>Which of the kept lines it is.</summary>
    [AutoNetworkedField]
    public int Line = -1;

    [AutoNetworkedField]
    public WGWayPoint[] Way = Array.Empty<WGWayPoint>();

    /// <summary>How far along each of those points is.</summary>
    [AutoNetworkedField]
    public float[] Along = Array.Empty<float>();

    [AutoNetworkedField]
    public WGWayStop[] Stops = Array.Empty<WGWayStop>();

    [AutoNetworkedField]
    public float Offset;

    [AutoNetworkedField]
    public float Side;

    [AutoNetworkedField]
    public WGTimetableClock Clock;

    /// <summary>How they made themselves, for whoever is seen to walk it. Null for one who has no character.</summary>
    [AutoNetworkedField]
    public WGCrewPortrait? Look;

    /// <summary>The line as it was last told them. Only the server has it.</summary>
    public WGTimetableLine? Told;
}
