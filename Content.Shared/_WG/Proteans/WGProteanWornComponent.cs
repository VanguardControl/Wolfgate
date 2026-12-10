using Content.Shared._Common.Consent;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Eui;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// On a Protean riding inside its harness on someone's back. A Protean host's back holds its own harness, so a rider's
/// harness goes inside that one instead (<see cref="StackContainer"/>).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGProteanWornComponent : Component
{
    /// <summary>Container in the harness that holds the Protean.</summary>
    public const string RiderContainer = "wg-protean-rider";

    /// <summary>Container in a Protean host's own harness that holds its rider's harness, with the rider inside.</summary>
    public const string StackContainer = "wg-protean-stack";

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
}

/// <summary>On someone wearing a Protean.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGProteanHostComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Protean;

    /// <summary>The host's action to offer the Protean their body.</summary>
    [DataField]
    public EntityUid? OfferAction;
}

/// <summary>On a host while a worn Protean's assist runs.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGProteanAssistComponent : Component
{
    [DataField, AutoNetworkedField]
    public WGProteanAssist Kind;

    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;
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
    /// <summary>When the assists are ready again; kept here so leaving and re-wearing doesn't reset it.</summary>
    [DataField, AutoPausedField]
    public TimeSpan NextAssist;

    /// <summary>How long tearing a bound Protean free takes.</summary>
    [DataField]
    public TimeSpan TearTime = TimeSpan.FromSeconds(10);

    /// <summary>The host's toggle that stops them tearing a bound Protean free.</summary>
    [DataField]
    public ProtoId<ConsentTogglePrototype> BindingConsent = "WGProteanBinding";

    /// <summary>Upkeep saved for each slot the Protean covers with nothing of the host's under it.</summary>
    [DataField]
    public float ContactSaving = 0.06f;

    /// <summary>Activation step time saved per contact slot.</summary>
    [DataField]
    public float ContactSeal = 0.06f;

    /// <summary>The three assists share this cooldown.</summary>
    [DataField]
    public TimeSpan AssistCooldown = TimeSpan.FromSeconds(60);

    [DataField]
    public TimeSpan MovementTime = TimeSpan.FromSeconds(7);

    [DataField]
    public float MovementSpeed = 1.4f;

    [DataField]
    public TimeSpan MedicalTime = TimeSpan.FromSeconds(60);

    /// <summary>Multiplies how long treating and carrying take.</summary>
    [DataField]
    public float MedicalDelay = 0.65f;

    [DataField]
    public TimeSpan ConstructionTime = TimeSpan.FromSeconds(60);

    /// <summary>How much faster tools work.</summary>
    [DataField]
    public float ConstructionSpeed = 1.35f;

    /// <summary>Mass a second while driving a downed host.</summary>
    [DataField]
    public float ControlDownedUpkeep = 0.3f;

    /// <summary>Mass a second while driving an awake host who said yes.</summary>
    [DataField]
    public float ControlConsentedUpkeep = 0.1f;

    /// <summary>Share of the damage a driven host takes that lands on the Protean too.</summary>
    [DataField]
    public float ControlDamageShare = 0.3f;

    /// <summary>Speed multiplier for a dead host the Protean walks.</summary>
    [DataField]
    public float ControlDeadSpeed = 0.5f;

    /// <summary>Granted to the host's body while the Protean drives it.</summary>
    [DataField]
    public EntProtoId ControlReleaseAction = "ActionWGProteanReleaseControl";

    /// <summary>Granted to the host while they wear the Protean.</summary>
    [DataField]
    public EntProtoId ControlOfferAction = "ActionWGProteanOfferControl";

    /// <summary>Granted to the host's own player while they wait inside.</summary>
    [DataField]
    public EntProtoId ControlTakeBackAction = "ActionWGProteanTakeBack";

    /// <summary>What the host's own player is moved into while the Protean drives.</summary>
    [DataField]
    public EntProtoId ControlPassenger = "WGProteanPassenger";

    [DataField]
    public List<EntProtoId> WornActions = new()
    {
        "ActionWGProteanLeave", "ActionWGProteanBind", "ActionWGProteanSuit", "ActionWGProteanControl",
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
