using Robust.Shared.GameStates;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// A Protean's harness: the modsuit control unit grown on its back, powered by its nanomass. It can't be taken off
/// the Protean it belongs to.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGProteanHarnessComponent : Component
{
    /// <summary>The Protean it grew from.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Protean;

    /// <summary>
    /// Nanomass one joule of suit drain costs. Suits draw tens of joules a second and a body is only 100 mass, so
    /// this is what makes a full load last about 25 minutes in plates.
    /// </summary>
    [DataField]
    public float MassPerJoule = 1f / 6000f;

    /// <summary>Nanomass lost per point of damage the plates stop.</summary>
    [DataField]
    public float SoakCost = 0.2f;

    /// <summary>When a charger may next be told it does nothing.</summary>
    [DataField, AutoPausedField]
    public TimeSpan NextChargerPopup;

    /// <summary>How often that popup may show.</summary>
    [DataField]
    public TimeSpan ChargerPopupInterval = TimeSpan.FromSeconds(20);
}

/// <summary>The layer of a Protean's own body that fills its jumpsuit slot, so pockets and an ID work without clothes.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGProteanWeaveComponent : Component;

/// <summary>Raised on a Protean that can't hold its suit: it ran thin or an EMP hit it.</summary>
[ByRefEvent]
public readonly record struct WGProteanSlackEvent(bool DropPlates);
