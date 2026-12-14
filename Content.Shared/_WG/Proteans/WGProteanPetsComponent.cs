using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// A Protean's sludge pet: a share of its mass split off as a small companion that follows it, costs upkeep while it
/// is out, rolls back on recall and can take the Protean's focus. Tuning lives here, on the Protean.
/// </summary>
[RegisterComponent]
public sealed partial class WGProteanPetsComponent : Component
{
    [DataField]
    public EntProtoId PetPrototype = "WGProteanSludgePet";

    /// <summary>Mass the pet takes with it, and gives back when it rejoins.</summary>
    [DataField]
    public float PetMass = 15f;

    /// <summary>Mass a second the pet costs the Protean while it is out.</summary>
    [DataField]
    public float Upkeep = 0.02f;

    [DataField]
    public TimeSpan UpkeepInterval = TimeSpan.FromSeconds(1);

    /// <summary>A recalled pet that hasn't rolled back by then dissolves where it is and its mass returns.</summary>
    [DataField]
    public TimeSpan RecallDelay = TimeSpan.FromSeconds(5);

    /// <summary>A recalled pet this close rejoins.</summary>
    [DataField]
    public float RejoinReach = 1.2f;

    /// <summary>A pet farther than this from the Protean, or on another map, dissolves back into it.</summary>
    [DataField]
    public float LeashRange = 30f;

    [DataField]
    public List<EntProtoId> Actions = new() { "ActionWGProteanPetSplit", "ActionWGProteanPetRecall", "ActionWGProteanPetFocus" };

    /// <summary>The one of <see cref="Actions"/> on the bar only while no pet is out; the others are only while one is.</summary>
    [DataField]
    public EntProtoId SplitAction = "ActionWGProteanPetSplit";

    [DataField]
    public List<EntityUid> ActionEntities = new();

    /// <summary>The action on the pet that sends the player back to the Protean.</summary>
    [DataField]
    public EntProtoId ReturnAction = "ActionWGProteanPetReturn";

    /// <summary>The action on the pet that switches between humming and plain speech.</summary>
    [DataField]
    public EntProtoId SpeechAction = "ActionWGProteanPetSpeech";

    /// <summary>The pet that is out, if any.</summary>
    [DataField]
    public EntityUid? Pet;
}

/// <summary>On a Protean's sludge pet.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGProteanPetComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Protean;

    /// <summary>The Protean's accent colour, which tints the pet.</summary>
    [DataField, AutoNetworkedField]
    public Color Accent = Color.White;

    /// <summary>The accent everything it says comes out in while it hums.</summary>
    [DataField]
    public string Hum = "WGProteanHum";

    /// <summary>It speaks plainly instead of humming; every pet starts out humming.</summary>
    [DataField]
    public bool Plain;

    /// <summary>Mass the pet carries, returned when it rejoins and spilled as slurry if it's destroyed.</summary>
    [DataField]
    public float Mass;

    /// <summary>The slurry its mass spills as.</summary>
    [DataField]
    public EntProtoId Slurry = "WGProteanSlurry";

    /// <summary>The entity it is following: the Protean, or the host it rides.</summary>
    [DataField]
    public EntityUid? Following;

    /// <summary>When a recalled pet gives up rolling back and dissolves instead; game time.</summary>
    [DataField]
    public TimeSpan? RecallAt;

    [DataField]
    public TimeSpan NextUpkeep;

    [DataField]
    public EntityUid? ReturnActionEntity;

    [DataField]
    public EntityUid? SpeechActionEntity;
}

/// <summary>The sprite layer of a sludge pet that takes its Protean's accent.</summary>
public enum WGProteanPetLayers : byte
{
    Body,
}

/// <summary>
/// On a Protean whose connected player is focused on its sludge pet. The body has nobody in it, so it counts as empty
/// everywhere, but it shows as awake with its attention elsewhere rather than as SSD.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGProteanAwayComponent : Component;

public sealed partial class WGProteanPetSplitActionEvent : InstantActionEvent;

public sealed partial class WGProteanPetRecallActionEvent : InstantActionEvent;

public sealed partial class WGProteanPetFocusActionEvent : InstantActionEvent;

public sealed partial class WGProteanPetReturnActionEvent : InstantActionEvent;

public sealed partial class WGProteanPetSpeechActionEvent : InstantActionEvent;
