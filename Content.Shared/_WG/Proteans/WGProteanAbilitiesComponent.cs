using Content.Shared._WG.Modsuits;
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

    /// <summary>Shots a set of plates changes, by plate pattern: TSF plates superheat the heavy shot, pirate plates scatter.</summary>
    [DataField]
    public Dictionary<ProtoId<ModPatternPrototype>, Dictionary<WGProteanShot, WGProteanShotEntry>> PlateShots = new();

    /// <summary>Plates that can build a charge for the stun shot; police plates.</summary>
    [DataField]
    public List<ProtoId<ModPatternPrototype>> StunPlates = new();

    /// <summary>
    /// Mass shed as slurry for each point of damage in a shot from a gun too heavy for a Protean: a two-handed one, or
    /// anything Large and up. Energy weapons count the same.
    /// </summary>
    [DataField]
    public float RecoilPerDamage = 0.04f;

    /// <summary>The least a round from such a gun sheds, for rubber, disablers and the like.</summary>
    [DataField]
    public float RecoilFloor = 0.25f;

    /// <summary>The least a grenade or rocket sheds; most of its damage isn't in the shot.</summary>
    [DataField]
    public float WarheadRecoil = 3f;

    /// <summary>Opens a console the host stands at, for a worn Protean.</summary>
    [DataField]
    public float ConsoleReach = 1.5f;

    /// <summary>Drift a Protean feels, as a share of what it would; the Coda that made it has less hold on it.</summary>
    [DataField]
    public float DriftFelt = 0.6f;

    /// <summary>Drift a host keeps off just for wearing a Protean.</summary>
    [DataField]
    public float HostDriftBase;

    /// <summary>Drift a host keeps off for each slot the Protean covers on bare skin.</summary>
    [DataField]
    public float HostDriftPerContact = 0.07f;

    /// <summary>Worn actions the Protean keeps while it drives its host's body, so it can tend them without letting go.</summary>
    [DataField]
    public List<EntProtoId> DriverActions = new() { "ActionWGProteanKnit", "ActionWGProteanDraw" };

    /// <summary>Shots it can make with nobody wearing it.</summary>
    [DataField]
    public List<WGProteanShot> OwnShots = new() { WGProteanShot.Steady, WGProteanShot.Caustic };

    /// <summary>Actions it has while nobody wears it, each with the worn action it stands for and shares a cooldown with.</summary>
    [DataField]
    public Dictionary<EntProtoId, EntProtoId> OwnActions = new()
    {
        ["ActionWGProteanOwnShot"] = "ActionWGProteanShot",
        ["ActionWGProteanOwnShotMode"] = "ActionWGProteanShotMode",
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

    /// <summary>A glob that eats into what it hits; works unworn.</summary>
    Caustic,

    /// <summary>A charged shot that drains stamina; police plates only.</summary>
    Stun,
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

/// <summary>Raised on a Protean that has just taken hold of its host's body.</summary>
[ByRefEvent]
public readonly record struct WGProteanDrivingEvent(EntityUid Host);

public sealed partial class WGProteanShotActionEvent : WorldTargetActionEvent;

public sealed partial class WGProteanShotModeActionEvent : InstantActionEvent;

/// <summary>A worn Protean opens a wheel of its other actions, which come off its bar for it.</summary>
public sealed partial class WGProteanWheelActionEvent : InstantActionEvent
{
    /// <summary>The actions the wheel holds, all instant ones.</summary>
    [DataField]
    public List<EntProtoId> Actions = new();

    /// <summary>Lists the shots it can make in place of the actions, to choose one.</summary>
    [DataField]
    public bool Shots;
}

public sealed partial class WGProteanWhipActionEvent : InstantActionEvent;

public sealed partial class WGProteanDecoyActionEvent : InstantActionEvent;

public sealed partial class WGProteanCellActionEvent : EntityTargetActionEvent;

public sealed partial class WGProteanFetchActionEvent : EntityTargetActionEvent;

public sealed partial class WGProteanKnitActionEvent : InstantActionEvent;

public sealed partial class WGProteanDrawActionEvent : InstantActionEvent;

public sealed partial class WGProteanConsoleActionEvent : EntityTargetActionEvent;
