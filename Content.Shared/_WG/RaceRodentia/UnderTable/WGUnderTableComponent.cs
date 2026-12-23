using Content.Shared.Alert;
using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceRodentia.UnderTable;

/// <summary>
/// A sneaking body that carries nothing goes flat: it runs under tables, and can't use its hands. See
/// <see cref="WGUnderTableSystem"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), Access(typeof(WGUnderTableSystem))]
public sealed partial class WGUnderTableComponent : Component
{
    /// <summary>Flat on the floor right now.</summary>
    [DataField, AutoNetworkedField]
    public bool Flat;

    /// <summary>Up again while still under a table, so that table lets go only once the body is out from under it.</summary>
    [DataField, AutoNetworkedField]
    public bool Leaving;

    /// <summary>Outer clothing too bulky to go flat in.</summary>
    [DataField]
    public EntityWhitelist Bulky = new();

    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGRodentiaFlat";
}
