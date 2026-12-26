using Content.Shared.Tag;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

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

    /// <summary>Who wears the Protean, while someone does.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Host;

    /// <summary>The host said yes to the Protean binding on: tearing it free takes time, or can't be done.</summary>
    [DataField, AutoNetworkedField]
    public bool Bound;

    /// <summary>Slots the Protean covers with nothing of its wearer's under it.</summary>
    [DataField, AutoNetworkedField]
    public int Contact;

    /// <summary>Share of the Protean's upkeep and the suit's draw saved per contact slot.</summary>
    [DataField]
    public float ContactSaving;

    /// <summary>Raw material the wearer feeds by clicking the harness with it; anything else takes the Feed verb.</summary>
    [DataField]
    public HashSet<ProtoId<TagPrototype>> ClickFed = new() { "Sheet", "Ingot", "Ore" };

    /// <summary>Set while code moves the harness between backs, so it isn't treated as torn off.</summary>
    [ViewVariables]
    public bool Moving;

    /// <summary>
    /// Nanomass one joule of suit drain costs. Suits draw tens of joules a second and a body is only 100 mass, so
    /// this is what makes a full load last about 25 minutes in plates.
    /// </summary>
    [DataField]
    public float MassPerJoule = 1f / 6000f;

    /// <summary>Nanomass lost per point of damage the plates, or a shield built into them, stop.</summary>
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

/// <summary>Raised on a Protean once its harness has grown and the bag it replaced is stowed.</summary>
[ByRefEvent]
public readonly record struct WGProteanHarnessGrownEvent(EntityUid Harness);
