using Content.Shared.Actions;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Proteans;

/// <summary>On a host whose body the Protean they wear is driving.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGProteanControlledComponent : Component
{
    /// <summary>Container on the host that holds <see cref="Passenger"/>.</summary>
    public const string PassengerContainer = "wg-protean-passenger";

    [DataField, AutoNetworkedField]
    public EntityUid Protean;

    /// <summary>The host said yes while awake, so waking doesn't end it.</summary>
    [DataField, AutoNetworkedField]
    public bool Consented;

    /// <summary>Speed multiplier while the host is dead.</summary>
    [DataField, AutoNetworkedField]
    public float DeadSpeed = 0.5f;

    /// <summary>The Protean's mind, visiting the host.</summary>
    [DataField]
    public EntityUid? ProteanMind;

    /// <summary>The host's own mind, visiting <see cref="Passenger"/> while the Protean drives.</summary>
    [DataField]
    public EntityUid? HostMind;

    /// <summary>Where the host's own player waits, inside their body.</summary>
    [DataField]
    public EntityUid? Passenger;

    /// <summary>The Protean's way out, on the host's body while it drives.</summary>
    [DataField]
    public EntityUid? ReleaseAction;

    /// <summary>The host's own critical actions, taken off the body while the Protean drives and put back after.</summary>
    [DataField]
    public HashSet<EntityUid> HiddenActions = new();

    /// <summary>The worn actions the Protean keeps on the body while it drives (<see cref="WGProteanAbilitiesComponent.DriverActions"/>).</summary>
    [DataField]
    public List<EntityUid> DriverActions = new();

    /// <summary>The Protean has been told it can't hold on much longer.</summary>
    [DataField]
    public bool Warned;

    /// <summary>Set while control is being handed back, so nothing ends it twice.</summary>
    public bool Ending;
}

/// <summary>A host's own player while a Protean drives their body: they watch from inside and can take it back.</summary>
[RegisterComponent]
public sealed partial class WGProteanPassengerComponent : Component
{
    [DataField]
    public EntityUid Host;

    [DataField]
    public EntityUid? TakeBackAction;
}

/// <summary>A worn Protean takes a downed host's body, or asks an awake one for it.</summary>
public sealed partial class WGProteanControlActionEvent : InstantActionEvent;

/// <summary>The Protean, driving its host, gives the body back.</summary>
public sealed partial class WGProteanReleaseControlActionEvent : InstantActionEvent;

/// <summary>A host offers the Protean they wear their body.</summary>
public sealed partial class WGProteanOfferControlActionEvent : InstantActionEvent;

/// <summary>A host takes their body back from the Protean driving it.</summary>
public sealed partial class WGProteanTakeBackActionEvent : InstantActionEvent;
