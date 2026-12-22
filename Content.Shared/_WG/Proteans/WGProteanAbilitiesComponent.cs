using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// What a worn Protean can do with its own mass: shoot it, grow a whip into the host's hand, split off a decoy or a
/// hostile cell, send a blob to fetch something, and tend the host. The plain shots, whip, decoy and cell work from its
/// own body too. Each costs nanomass and has its own cooldown, kept here so leaving and re-wearing doesn't reset it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGProteanAbilitiesComponent : Component
{
    /// <summary>The shot <see cref="WGProteanShotActionEvent"/> fires.</summary>
    [DataField, AutoNetworkedField]
    public WGProteanShot Shot = WGProteanShot.Steady;

    [DataField]
    public Dictionary<WGProteanShot, WGProteanShotEntry> Shots = new();

    /// <summary>Shots it can make with nobody wearing it.</summary>
    [DataField]
    public List<WGProteanShot> OwnShots = new() { WGProteanShot.Steady };

    /// <summary>Actions it has while nobody wears it, each with the worn action it stands for and shares a cooldown with.</summary>
    [DataField]
    public Dictionary<EntProtoId, EntProtoId> OwnActions = new()
    {
        ["ActionWGProteanOwnShot"] = "ActionWGProteanShot",
        ["ActionWGProteanOwnWhip"] = "ActionWGProteanWhip",
        ["ActionWGProteanOwnDecoy"] = "ActionWGProteanDecoy",
        ["ActionWGProteanOwnCell"] = "ActionWGProteanCell",
    };

    [DataField]
    public List<EntityUid> OwnActionEntities = new();

    /// <summary>Mass the shots, whip, decoy and cell leave alone while its host's plates are out; they would fall off.</summary>
    [DataField]
    public float PlateReserve = 20f;

    /// <summary>When each action is ready again, by worn action prototype; game time.</summary>
    [DataField]
    public Dictionary<string, TimeSpan> Ready = new();

    [DataField]
    public EntProtoId Whip = "WGProteanAlloyWhip";

    [DataField]
    public float WhipCost = 10f;

    [DataField]
    public TimeSpan WhipCooldown = TimeSpan.FromSeconds(60);

    /// <summary>The whip grown into the host's hand, or its own, while it lasts.</summary>
    [DataField]
    public EntityUid? GrownWhip;

    [DataField]
    public EntProtoId Decoy = "WGProteanDecoy";

    [DataField]
    public float DecoyCost = 10f;

    [DataField]
    public TimeSpan DecoyCooldown = TimeSpan.FromSeconds(45);

    [DataField]
    public EntProtoId Cell = "WGProteanHostileCell";

    [DataField]
    public float CellCost = 15f;

    [DataField]
    public TimeSpan CellCooldown = TimeSpan.FromSeconds(90);

    [DataField]
    public EntProtoId Fetcher = "WGProteanFetchBlob";

    /// <summary>The share of the Protean's mass a fetching blob takes with it, and brings back.</summary>
    [DataField]
    public float FetchShare = 0.2f;

    /// <summary>A blob needs at least this much mass to roll off.</summary>
    [DataField]
    public float FetchMinimum = 5f;

    [DataField]
    public TimeSpan FetchCooldown = TimeSpan.FromSeconds(20);

    [DataField]
    public float KnitCost = 15f;

    [DataField]
    public TimeSpan KnitCooldown = TimeSpan.FromSeconds(60);

    /// <summary>Wound damage closed, and bleeding slowed per part, by one knit.</summary>
    [DataField]
    public float KnitAmount = 15f;

    [DataField]
    public float DrawCost = 5f;

    [DataField]
    public TimeSpan DrawCooldown = TimeSpan.FromSeconds(15);
}

/// <summary>The shots a Protean can make of itself.</summary>
[Serializable, NetSerializable]
public enum WGProteanShot : byte
{
    /// <summary>One heavy slug, like a long arm.</summary>
    Heavy,

    /// <summary>A spray of small globs, like an SMG.</summary>
    Spray,

    /// <summary>A steady mid shot that spends little; works unworn.</summary>
    Steady,
}

[DataDefinition]
public sealed partial class WGProteanShotEntry
{
    [DataField(required: true)]
    public EntProtoId Projectile;

    [DataField]
    public int Count = 1;

    /// <summary>Total spread of the shots, in degrees.</summary>
    [DataField]
    public float Spread;

    [DataField]
    public float Speed = 20f;

    [DataField]
    public float Cost = 3f;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(1);
}

/// <summary>On a blob a worn Protean sent to fetch an item.</summary>
[RegisterComponent]
public sealed partial class WGProteanFetchComponent : Component
{
    [DataField]
    public EntityUid Protean;

    [DataField]
    public EntityUid Item;

    /// <summary>Mass the blob carries, returned when it rejoins and spilled as slurry if it's destroyed.</summary>
    [DataField]
    public float Mass;

    [DataField]
    public bool Carrying;

    public const string Container = "wg-protean-fetch";
}

/// <summary>On a hostile cell, so it can be told apart and kept off its host, or off the Protean with none.</summary>
[RegisterComponent]
public sealed partial class WGProteanCellComponent : Component
{
    [DataField]
    public EntityUid Host;
}

/// <summary>Raised on a Protean once it is worn and its worn actions are granted.</summary>
[ByRefEvent]
public readonly record struct WGProteanWornEvent(EntityUid Host);

public sealed partial class WGProteanShotActionEvent : WorldTargetActionEvent;

public sealed partial class WGProteanShotModeActionEvent : InstantActionEvent;

public sealed partial class WGProteanWhipActionEvent : InstantActionEvent;

public sealed partial class WGProteanDecoyActionEvent : InstantActionEvent;

public sealed partial class WGProteanCellActionEvent : EntityTargetActionEvent;

public sealed partial class WGProteanFetchActionEvent : EntityTargetActionEvent;

public sealed partial class WGProteanKnitActionEvent : InstantActionEvent;

public sealed partial class WGProteanDrawActionEvent : InstantActionEvent;
