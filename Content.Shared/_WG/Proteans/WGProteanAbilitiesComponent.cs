using Content.Shared._WG.Modsuits;
using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// What a Protean can do with its own mass. The shots, the whip, the double and the biter are the same actions from its
/// own body and from its host's back; sending a blob to fetch something and tending the host need a host. Each costs
/// nanomass and has its own cooldown, kept here so leaving and re-wearing doesn't reset it.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGProteanAbilitiesComponent : Component
{
    [DataField]
    public Dictionary<WGProteanShot, WGProteanShotEntry> Shots = new();

    /// <summary>What the plate shot is from plates that do something of their own with it, by their pattern.</summary>
    [DataField]
    public Dictionary<ProtoId<ModPatternPrototype>, WGProteanShotEntry> PlateShots = new();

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

    /// <summary>Drift a host keeps off just for wearing a Protean, and more for each slot it covers on bare skin.</summary>
    [DataField]
    public float HostDriftBase = 0.1f;

    [DataField]
    public float HostDriftPerContact = 0.05f;

    /// <summary>Worn actions the Protean keeps while it drives its host's body, so it can tend them without letting go.</summary>
    [DataField]
    public List<EntProtoId> DriverActions = new() { "ActionWGProteanTend" };

    /// <summary>
    /// Actions it always has, worn or not, so they never move on its bar. Only its own body has to be free to act for
    /// them; on a host's back they go by the host.
    /// </summary>
    [DataField]
    public List<EntProtoId> Actions = new()
    {
        "ActionWGProteanShot", "ActionWGProteanShotCaustic", "ActionWGProteanShotPlate",
        "ActionWGProteanWhip", "ActionWGProteanDecoy", "ActionWGProteanCell",
    };

    [DataField]
    public List<EntityUid> ActionEntities = new();

    /// <summary>The one of <see cref="Actions"/> whose description says what the plates do with it.</summary>
    [DataField]
    public EntProtoId PlateShotAction = "ActionWGProteanShotPlate";

    /// <summary>What that description says now.</summary>
    [ViewVariables]
    public LocId? PlateShotDoes;

    /// <summary>Mass the shots, whip, double and biter leave alone while its host's plates are out; they would fall off.</summary>
    [DataField]
    public float PlateReserve = 20f;

    /// <summary>When each action is ready again, by action prototype; game time.</summary>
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

    /// <summary>Mass tending costs when it closes wounds, whether or not it draws something out too.</summary>
    [DataField]
    public float KnitCost = 15f;

    [DataField]
    public TimeSpan KnitCooldown = TimeSpan.FromSeconds(60);

    /// <summary>Wound damage closed, and bleeding slowed per part, by one tending.</summary>
    [DataField]
    public float KnitAmount = 15f;

    /// <summary>Mass tending costs when all it does is draw something out.</summary>
    [DataField]
    public float DrawCost = 5f;

    [DataField]
    public TimeSpan DrawCooldown = TimeSpan.FromSeconds(15);

    /// <summary>The least mass a drawn round or shard is worth once eaten.</summary>
    [DataField]
    public float DrawnMass = 1f;
}

/// <summary>The shots a Protean can make of itself.</summary>
[Serializable, NetSerializable]
public enum WGProteanShot : byte
{
    /// <summary>A mid shot that spends little.</summary>
    Steady,

    /// <summary>A glob that eats into what it hits.</summary>
    Caustic,

    /// <summary>A slug of its plates, which have to be out; it sticks its target to the floor, or does what those plates do instead.</summary>
    Plate,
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

    [DataField]
    public WGProteanSound Sound = WGProteanSound.ShotSteady;

    /// <summary>For a plate shot, what these plates make of it, as its button says.</summary>
    [DataField]
    public LocId? Does;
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

public sealed partial class WGProteanShotActionEvent : WorldTargetActionEvent
{
    [DataField(required: true)]
    public WGProteanShot Shot;
}

public sealed partial class WGProteanWhipActionEvent : InstantActionEvent;

public sealed partial class WGProteanDecoyActionEvent : InstantActionEvent;

public sealed partial class WGProteanCellActionEvent : EntityTargetActionEvent;

public sealed partial class WGProteanFetchActionEvent : EntityTargetActionEvent;

public sealed partial class WGProteanTendActionEvent : InstantActionEvent;

public sealed partial class WGProteanConsoleActionEvent : EntityTargetActionEvent;
