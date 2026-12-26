using Content.Shared.Alert;
using Content.Shared.Damage;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// What a Protean does around a ship with its own body or from its host's back: plug a breach, feel out a door or an item,
/// eat the furniture and fold down into its seed. Holds the actions for all of it, how it is tuned, and its hunger's voice.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGProteanWorkComponent : Component
{
    /// <summary>Granted once and kept, worn or not.</summary>
    [DataField]
    public List<EntProtoId> Actions = new()
    {
        "ActionWGProteanPlug", "ActionWGProteanFeel", "ActionWGProteanEat", "ActionWGProteanFold",
    };

    /// <summary>The ones it keeps on its host's body while it drives.</summary>
    [DataField]
    public List<EntProtoId> DriverActions = new() { "ActionWGProteanPlug", "ActionWGProteanFeel", "ActionWGProteanEat" };

    [DataField]
    public List<EntityUid> ActionEntities = new();

    /// <summary>How far it reaches, in tiles, from the middle of the body it acts from.</summary>
    [DataField]
    public float Reach = 1.9f;

    [DataField]
    public EntProtoId Patch = "WGProteanPatch";

    [DataField]
    public float PlugCost = 15f;

    [DataField]
    public TimeSpan PlugTime = TimeSpan.FromSeconds(4);

    /// <summary>How long drawing a patch back in takes.</summary>
    [DataField]
    public TimeSpan TakeUpTime = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan FeelTime = TimeSpan.FromSeconds(2);

    /// <summary>How far past a door it feels footsteps, in tiles.</summary>
    [DataField]
    public float FeelRange = 5f;

    /// <summary>Where everything near was when it laid its hand on the door, to tell what has moved since.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, EntityCoordinates> Felt = new();

    /// <summary>What it may eat of a room, what it thinks about when hungry and what materials taste of.</summary>
    [DataField]
    public ProtoId<WGProteanAppetitePrototype> Appetite = "WGProtean";

    /// <summary>Mass one bite takes out of a piece of furniture.</summary>
    [DataField]
    public float ChewBite = 10f;

    [DataField]
    public TimeSpan ChewTime = TimeSpan.FromSeconds(2);

    /// <summary>Nothing this close to a shopkeeper is eaten, in tiles.</summary>
    [DataField]
    public float ShopRange = 7f;

    /// <summary>The least mass it can fold down with.</summary>
    [DataField]
    public float FoldMinimum = 25f;

    [DataField]
    public TimeSpan FoldTime = TimeSpan.FromSeconds(3);

    [DataField]
    public EntProtoId UnfoldAction = "ActionWGProteanUnfold";

    [DataField]
    public TimeSpan UnfoldTime = TimeSpan.FromSeconds(5);

    [DataField]
    public float UnfoldCost = 10f;

    /// <summary>Below this much mass its hunger talks to it, until it runs thin.</summary>
    [DataField]
    public float HungryMass = 40f;

    [DataField]
    public float HungerRange = 4f;

    /// <summary>How long after going hungry it first thinks of food.</summary>
    [DataField]
    public TimeSpan HungerOnset = TimeSpan.FromSeconds(20);

    [DataField]
    public TimeSpan HungerMinInterval = TimeSpan.FromMinutes(3);

    [DataField]
    public TimeSpan HungerMaxInterval = TimeSpan.FromMinutes(5);

    /// <summary>When it next thinks of food; null while it isn't hungry.</summary>
    [DataField, AutoPausedField]
    public TimeSpan? NextHunger;

    /// <summary>The last thing it told itself, so it doesn't say it twice running.</summary>
    [DataField]
    public LocId? LastHunger;

    /// <summary>Materials it has tasted this round, by prototype.</summary>
    [DataField]
    public HashSet<string> Tasted = new();
}

/// <summary>
/// On a Protean that folded down into its seed by choice: awake inside it, with no clock running and all its mass, until
/// it stands up. <see cref="WGProteanDormantComponent"/> is on it too.
/// </summary>
[RegisterComponent]
public sealed partial class WGProteanFoldedComponent : Component
{
    /// <summary>The damage it folded down with and stands up with again.</summary>
    [DataField]
    public DamageSpecifier Damage = new();

    [DataField]
    public EntityUid? UnfoldAction;

    /// <summary>Shown in place of a collapsed seed's alert.</summary>
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGProteanFolded";
}

/// <summary>On furniture a Protean has eaten part of.</summary>
[RegisterComponent]
public sealed partial class WGProteanBittenComponent : Component
{
    /// <summary>Mass there was in the whole thing.</summary>
    [DataField]
    public float Whole;

    /// <summary>Mass still left in it.</summary>
    [DataField]
    public float Left;
}

/// <summary>
/// A part of a Protean laid over a hull breach. It is anchored to a tile of its own over a hole, or to a floor with a side
/// open to space, and holds air in on every side that is open. Everything ends in it being deleted, which gives the hole back.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGProteanPatchComponent : Component
{
    /// <summary>The tile a patch lays over a hole.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> Tile = "WGProteanPatch";

    /// <summary>What was there before, put back when the patch goes.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> Under = "Space";

    [DataField]
    public TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    /// <summary>How long before the end it starts to warn.</summary>
    [DataField]
    public TimeSpan WarnTime = TimeSpan.FromMinutes(1);

    [DataField]
    public TimeSpan WarnInterval = TimeSpan.FromSeconds(20);

    /// <summary>Mass a Protean gets for drawing it back in.</summary>
    [DataField]
    public float Refund = 10f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ExpiresAt;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextWarning;
}
