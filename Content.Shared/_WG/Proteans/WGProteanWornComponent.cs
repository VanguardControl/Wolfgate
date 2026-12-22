using Content.Shared._Common.Consent;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Eui;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>On a Protean riding inside its harness on someone's back.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGProteanWornComponent : Component
{
    /// <summary>Container in the harness that holds the Protean.</summary>
    public const string RiderContainer = "wg-protean-rider";

    [DataField, AutoNetworkedField]
    public EntityUid Host;

    [DataField, AutoNetworkedField]
    public EntityUid Harness;

    /// <summary>The weave grown on the host, if their jumpsuit slot was empty.</summary>
    [DataField]
    public EntityUid? HostWeave;

    /// <summary>Actions the Protean has while worn.</summary>
    [DataField]
    public List<EntityUid> Actions = new();

    /// <summary>How long climbing out of a bag takes the Protean, set while being worn has taken that ability away.</summary>
    [DataField]
    public float? ResistTime;

    /// <summary>The host has been told the Protean is low on mass; cleared once it isn't.</summary>
    [DataField]
    public bool ToldLow;

    /// <summary>The host has been told the Protean runs thin; cleared once it doesn't.</summary>
    [DataField]
    public bool ToldThin;
}

/// <summary>On someone wearing a Protean.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGProteanHostComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Protean;
}

/// <summary>On a host while any of a worn Protean's assists runs; the movement one may run beside either of the others.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGProteanAssistComponent : Component
{
    /// <summary>The medical or construction assist, if one is switched on.</summary>
    [DataField, AutoNetworkedField]
    public WGProteanAssist? Held;

    /// <summary>When the movement assist ends, while it runs.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan? MovingUntil;
}

[Serializable, NetSerializable]
public enum WGProteanAssist : byte
{
    Movement,
    Medical,
    Construction,
}

/// <summary>Tuning for wearing a Protean; on the Protean.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGProteanWearableComponent : Component
{
    /// <summary>When the movement assist is ready again; kept here so leaving and re-wearing doesn't reset it.</summary>
    [DataField, AutoPausedField]
    public TimeSpan NextAssist;

    /// <summary>How long tearing a bound Protean free takes, for its host or for someone taking it off them.</summary>
    [DataField]
    public TimeSpan TearTime = TimeSpan.FromSeconds(10);

    /// <summary>How long after a no the same question can't be put to the same person.</summary>
    [DataField]
    public TimeSpan AskAgainDelay = TimeSpan.FromSeconds(30);

    /// <summary>The host is warned when the Protean falls below this much mass.</summary>
    [DataField]
    public float HostWarnMass = 25f;

    /// <summary>The host's toggle that stops them tearing a bound Protean free.</summary>
    [DataField]
    public ProtoId<ConsentTogglePrototype> BindingConsent = "WGProteanBinding";

    /// <summary>Upkeep saved for each slot the Protean covers with nothing of the host's under it.</summary>
    [DataField]
    public float ContactSaving = 0.06f;

    /// <summary>Activation step time saved per contact slot.</summary>
    [DataField]
    public float ContactSeal = 0.06f;

    /// <summary>The movement assist's cooldown; the other two are switched on and off.</summary>
    [DataField]
    public TimeSpan AssistCooldown = TimeSpan.FromSeconds(60);

    /// <summary>Mass a second while the medical or construction assist is on.</summary>
    [DataField]
    public float AssistUpkeep = 0.05f;

    [DataField]
    public TimeSpan MovementTime = TimeSpan.FromSeconds(7);

    [DataField]
    public float MovementSpeed = 1.4f;

    /// <summary>Multiplies how long treating and carrying take.</summary>
    [DataField]
    public float MedicalDelay = 0.65f;

    /// <summary>How much faster tools work.</summary>
    [DataField]
    public float ConstructionSpeed = 1.35f;

    [DataField]
    public List<EntProtoId> WornActions = new()
    {
        "ActionWGProteanLeave", "ActionWGProteanBind", "ActionWGProteanSuit",
        "ActionWGProteanAssistMovement", "ActionWGProteanAssistMedical", "ActionWGProteanAssistConstruction",
        "ActionWGProteanShot", "ActionWGProteanShotMode", "ActionWGProteanWhip", "ActionWGProteanDecoy",
        "ActionWGProteanCell", "ActionWGProteanFetch", "ActionWGProteanKnit", "ActionWGProteanDraw", "ActionWGProteanConsole",
    };
}

public sealed partial class WGProteanLeaveActionEvent : InstantActionEvent;

public sealed partial class WGProteanBindActionEvent : InstantActionEvent;

public sealed partial class WGProteanSuitActionEvent : InstantActionEvent;

public sealed partial class WGProteanAssistActionEvent : InstantActionEvent
{
    [DataField(required: true)]
    public WGProteanAssist Assist;
}

/// <summary>The host finished tearing a bound Protean off.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanTearDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on whoever treats a wound, to scale how long it takes.</summary>
[ByRefEvent]
public record struct WGHealingDelayEvent(float Multiplier);

/// <summary>A yes or no put to another player.</summary>
[Serializable, NetSerializable]
public sealed class WGProteanAskEuiState(string title, string body, string accept, string decline) : EuiStateBase
{
    public readonly string Title = title;
    public readonly string Body = body;
    public readonly string Accept = accept;
    public readonly string Decline = decline;
}

[Serializable, NetSerializable]
public sealed class WGProteanAskEuiMessage(bool accepted) : EuiMessageBase
{
    public readonly bool Accepted = accepted;
}
