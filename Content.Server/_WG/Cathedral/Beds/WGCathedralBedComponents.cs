namespace Content.Server._WG.Cathedral.Beds;

/// <summary>On the door of a house in one of the Shard's villages that is shut from the inside, except while somebody sleeps in there.</summary>
[RegisterComponent, Access(typeof(WGCathedralBedSystem))]
public sealed partial class WGSleepersDoorComponent : Component;

/// <summary>On somebody asleep on the Shard, or left standing by whoever played them.</summary>
[RegisterComponent, Access(typeof(WGCathedralBedSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralAsleepComponent : Component
{
    /// <summary>Since when they have been, or since they were last hurt.</summary>
    [ViewVariables]
    public TimeSpan Since;

    /// <summary>When they fell asleep, for the dream.</summary>
    [ViewVariables]
    public TimeSpan Fell;

    /// <summary>How hurt they were at the last look.</summary>
    public float Hurt;

    /// <summary>What somebody has laid over them.</summary>
    [ViewVariables]
    public EntityUid? Blanket;
}

/// <summary>On somebody who was put to bed: which bed, and behind which door.</summary>
[RegisterComponent, Access(typeof(WGCathedralBedSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGTuckedInComponent : Component
{
    [ViewVariables]
    public EntityUid Bed, Door;

    /// <summary>They have been told where they are.</summary>
    public bool Told;
}
