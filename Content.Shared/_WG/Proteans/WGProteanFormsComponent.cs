using Content.Shared.Access;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Polymorph;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>The shapes a Protean can take besides its body: a puddle, an object it copies or a small animal.</summary>
[RegisterComponent]
public sealed partial class WGProteanFormsComponent : Component
{
    /// <summary>Holds the hidden projector that object copies go through.</summary>
    public const string MimicContainer = "wg-protean-mimic";

    /// <summary>Spawned once into <see cref="MimicContainer"/> on the first copy.</summary>
    [DataField]
    public EntProtoId MimicProjector = "WGProteanMimicProjector";

    /// <summary>Mass a change of shape costs.</summary>
    [DataField]
    public float ChangeCost = 5f;

    /// <summary>The puddle for each look a player can pick.</summary>
    [DataField]
    public Dictionary<WGProteanPuddle, ProtoId<PolymorphPrototype>> Puddles = new()
    {
        [WGProteanPuddle.Slime] = "WGProteanPuddleSlime",
        [WGProteanPuddle.Spill] = "WGProteanPuddleSpill",
    };

    /// <summary>Small animals it can become, by the mob each turns it into.</summary>
    [DataField]
    public Dictionary<EntProtoId, ProtoId<PolymorphPrototype>> Animals = new();

    /// <summary>Anything it carries larger than this stays behind when the shape changes.</summary>
    [DataField]
    public string CarrySize = "Small";

    /// <summary>How many storage cells of what it carries go with it; the rest stays behind too.</summary>
    [DataField]
    public int CarryCells = 8;

    /// <summary>How long seeping under a door takes.</summary>
    [DataField]
    public TimeSpan SeepTime = TimeSpan.FromSeconds(5);

    /// <summary>How long it takes under a door the Protean has no access to.</summary>
    [DataField]
    public TimeSpan SeepTimeLocked = TimeSpan.FromSeconds(12);

    /// <summary>Doors made to hold someone, which nothing seeps under. One a timer runs, or that <see cref="CellAccess"/> opens, counts too.</summary>
    [DataField]
    public HashSet<EntProtoId> CellDoors = new();

    [DataField]
    public ProtoId<AccessLevelPrototype> CellAccess = "Brig";

    /// <summary>How long a broken disguise leaves the Protean staggered.</summary>
    [DataField]
    public TimeSpan MimicStagger = TimeSpan.FromSeconds(2);

    [DataField]
    public List<EntProtoId> Actions = new() { "ActionWGProteanPuddle", "ActionWGProteanMimicObject", "ActionWGProteanMimicAnimal" };

    [DataField]
    public List<EntityUid> ActionEntities = new();
}

/// <summary>On a Protean's other shape: the body it came from, which waits paused until it gathers.</summary>
[RegisterComponent]
public sealed partial class WGProteanFormComponent : Component
{
    [DataField]
    public EntityUid Body;

    /// <summary>A puddle costs a sixteenth of the body's upkeep; an animal costs it all.</summary>
    [DataField]
    public bool Pooled;

    /// <summary>The damage the shape started with, so only what changed since goes back to the body.</summary>
    [DataField]
    public DamageSpecifier Start = new();

    [DataField]
    public List<EntityUid> ActionEntities = new();
}

/// <summary>On a Protean copying an object, until the disguise breaks.</summary>
[RegisterComponent]
public sealed partial class WGProteanMimicComponent : Component;

public sealed partial class WGProteanPuddleActionEvent : InstantActionEvent;

public sealed partial class WGProteanMimicObjectActionEvent : EntityTargetActionEvent;

public sealed partial class WGProteanMimicAnimalActionEvent : InstantActionEvent;

public sealed partial class WGProteanSeepActionEvent : EntityTargetActionEvent;

/// <summary>A puddle finished threading under a door.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanSeepDoAfterEvent : SimpleDoAfterEvent;
