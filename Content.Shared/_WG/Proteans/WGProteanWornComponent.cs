using Content.Shared._Common.Consent;
using Content.Shared._Starlight.CollectiveMind;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Content.Shared.Eui;
using Content.Shared.Storage;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// On a Protean riding inside its harness on someone's back. A Protean host's back holds its own harness, so a rider's
/// harness goes inside that one instead (<see cref="StackContainer"/>).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGProteanWornComponent : Component
{
    /// <summary>Container in the harness that holds the Protean.</summary>
    public const string RiderContainer = "wg-protean-rider";

    /// <summary>Container in a Protean host's own harness that holds its rider's harness, with the rider inside.</summary>
    public const string StackContainer = "wg-protean-stack";

    /// <summary>Container in the harness that keeps the bag it took the place of, until the host gets it back.</summary>
    public const string BagContainer = "wg-protean-host-bag";

    [DataField, AutoNetworkedField]
    public EntityUid Host;

    [DataField, AutoNetworkedField]
    public EntityUid Harness;

    /// <summary>The bag the host had on, in <see cref="BagContainer"/>, or at their feet if not all of it fitted.</summary>
    [DataField]
    public EntityUid? HostBag;

    /// <summary>What came out of <see cref="HostBag"/> into the harness, with where in the bag each thing was, to go back with it.</summary>
    [DataField]
    public Dictionary<EntityUid, ItemStorageLocation> HostBagItems = new();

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

    /// <summary>The host can't answer for their body, and the Protean has been told.</summary>
    [DataField]
    public bool HostDown;

    /// <summary>Until when a second press of Leave lets go of a host it has sealed in.</summary>
    [DataField, AutoPausedField]
    public TimeSpan LeaveConfirmUntil;

    [DataField]
    public WGProteanLine Line = new();
}

/// <summary>One end of the private line between a worn Protean and its host, and what to put back when it closes.</summary>
[DataDefinition]
public sealed partial class WGProteanLine
{
    /// <summary>The line while it is open.</summary>
    [DataField]
    public ProtoId<CollectiveMindPrototype>? Channel;

    /// <summary>Whether the body had no collective mind before the line gave it one.</summary>
    [DataField]
    public bool AddedMind;

    /// <summary>The collective mind a bare <c>+</c> reached before the line took it.</summary>
    [DataField]
    public ProtoId<CollectiveMindPrototype>? OldMind;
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

    [DataField]
    public WGProteanLine Line = new();

    /// <summary>The tick something last struck the host, so what follows is told from burning, bleeding or thin air.</summary>
    [ViewVariables]
    public GameTick Struck;
}

/// <summary>On a host while the Protean they wear hurries their legs along.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGProteanAssistComponent : Component
{
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan MovingUntil;

    /// <summary>Tells the host their hands are held, with the clock on it.</summary>
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGProteanHandsHeld";
}

/// <summary>Tuning for wearing a Protean; on the Protean.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGProteanWearableComponent : Component
{
    /// <summary>When the movement assist is ready again; kept here so leaving and re-wearing doesn't reset it.</summary>
    [DataField, AutoPausedField]
    public TimeSpan NextAssist;

    /// <summary>How long tearing a bound Protean free takes its host, or taking any off a host who can't refuse takes someone else.</summary>
    [DataField]
    public TimeSpan TearTime = TimeSpan.FromSeconds(10);

    /// <summary>How long after a no the same question can't be put to the same person.</summary>
    [DataField]
    public TimeSpan AskAgainDelay = TimeSpan.FromSeconds(30);

    /// <summary>How long a question waits for an answer before it lapses.</summary>
    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(30);

    /// <summary>How long after the first press a second one lets go of a host it has sealed in.</summary>
    [DataField]
    public TimeSpan LeaveConfirmTime = TimeSpan.FromSeconds(3);

    /// <summary>How near its owner a bag left on the floor has to be to go back on them.</summary>
    [DataField]
    public float BagRange = 2f;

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

    /// <summary>The movement assist's cooldown.</summary>
    [DataField]
    public TimeSpan AssistCooldown = TimeSpan.FromSeconds(60);

    [DataField]
    public TimeSpan MovementTime = TimeSpan.FromSeconds(7);

    [DataField]
    public float MovementSpeed = 1.4f;

    /// <summary>Multiplies how long treating and carrying take the host, for as long as they wear the Protean.</summary>
    [DataField]
    public float MedicalDelay = 0.8f;

    /// <summary>How much faster the host's tools work, for as long as they wear the Protean.</summary>
    [DataField]
    public float ConstructionSpeed = 1.2f;

    /// <summary>Mass a second while driving a downed host.</summary>
    [DataField]
    public float ControlDownedUpkeep = 0.3f;

    /// <summary>Mass a second while driving an awake host who said yes.</summary>
    [DataField]
    public float ControlConsentedUpkeep = 0.1f;

    /// <summary>Share of every hit a host takes that lands on the Protean too, driving them or not.</summary>
    [DataField]
    public float ControlDamageShare = 0.3f;

    /// <summary>Speed multiplier for a dead host the Protean walks.</summary>
    [DataField]
    public float ControlDeadSpeed = 0.5f;

    /// <summary>At this much mass a driver is warned that it can't hold on much longer.</summary>
    [DataField]
    public float ControlWarnMass = 15f;

    /// <summary>A Protean driving a host or focused on its pet is told its own body is being hurt at most this often.</summary>
    [DataField]
    public TimeSpan AwayHurtInterval = TimeSpan.FromSeconds(5);

    /// <summary>When it can next be told.</summary>
    [DataField, AutoPausedField]
    public TimeSpan NextAwayHurt;

    /// <summary>Takes control; the host's body has it too while the Protean drives it, lit, and there it gives the body back.</summary>
    [DataField]
    public EntProtoId ControlAction = "ActionWGProteanControl";

    /// <summary>Granted to the host while they wear the Protean.</summary>
    [DataField]
    public EntProtoId ControlOfferAction = "ActionWGProteanOfferControl";

    /// <summary>Granted to the host's own player while they wait inside.</summary>
    [DataField]
    public EntProtoId ControlTakeBackAction = "ActionWGProteanTakeBack";

    /// <summary>What the host's own player is moved into while the Protean drives.</summary>
    [DataField]
    public EntProtoId ControlPassenger = "WGProteanPassenger";

    /// <summary>The private line between a worn Protean and its host.</summary>
    [DataField]
    public ProtoId<CollectiveMindPrototype> InsideLine = "WGProteanInside";

    /// <summary>What a critical body is given to end or leave itself with; hidden from the Protean while it drives.</summary>
    [DataField]
    public HashSet<EntProtoId> ControlHiddenActions = new()
    {
        "ActionCritSuccumb", "ActionCritFakeDeath", "ActionCritLastWords",
        "WGActionWolfmedSuccumb", "WGActionWolfmedLastWords", "WGActionWolfmedWaitAsGhost",
    };

    [DataField]
    public List<EntProtoId> WornActions = new()
    {
        "ActionWGProteanLeave", "ActionWGProteanSuit", "ActionWGProteanControl",
        "ActionWGProteanAssistMovement",
        "ActionWGProteanShot", "ActionWGProteanShotMode", "ActionWGProteanWhip", "ActionWGProteanDecoy",
        "ActionWGProteanCell", "ActionWGProteanFetch", "ActionWGProteanKnit", "ActionWGProteanDraw", "ActionWGProteanConsole",
        "ActionWGProteanShotWheel", "ActionWGProteanAssistWheel", "ActionWGProteanTendWheel",
    };
}

public sealed partial class WGProteanLeaveActionEvent : InstantActionEvent;

public sealed partial class WGProteanSuitActionEvent : InstantActionEvent;

/// <summary>A worn Protean hurries its host's legs along.</summary>
public sealed partial class WGProteanAssistActionEvent : InstantActionEvent;

/// <summary>The host finished tearing a bound Protean off, or someone else finished pulling one off them.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanTearDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on whoever treats a wound, to scale how long it takes.</summary>
[ByRefEvent]
public record struct WGHealingDelayEvent(float Multiplier);

/// <summary>A yes or no put to another player, with a tick box of its own if <paramref name="option"/> names one.</summary>
[Serializable, NetSerializable]
public sealed class WGProteanAskEuiState(string title, string body, string accept, string decline, string? option = null, string? optionHint = null)
    : EuiStateBase
{
    public readonly string Title = title;
    public readonly string Body = body;
    public readonly string Accept = accept;
    public readonly string Decline = decline;
    public readonly string? Option = option;
    public readonly string? OptionHint = optionHint;
}

[Serializable, NetSerializable]
public sealed class WGProteanAskEuiMessage(bool accepted, bool option = false) : EuiMessageBase
{
    public readonly bool Accepted = accepted;
    public readonly bool Option = option;
}
