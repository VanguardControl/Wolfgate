using Robust.Shared.GameStates;

namespace Content.Shared._WG.ActionLayouts;

/// <summary>
/// Gives this body's action bar an order of its own, saved per player and shared by bodies with the same
/// <see cref="Key"/>. Bodies without the component share the order under <see cref="WGActionLayoutRules.DefaultKey"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGActionLayoutComponent : Component
{
    /// <summary>
    /// What the order is saved under, at most <see cref="WGActionLayoutRules.MaxKeyLength"/> characters. Apart from the
    /// shared one, orders are only saved for keys that some entity prototype sets. A renamed key needs an entry in
    /// WGLegacyPrototypeIds.ActionLayoutKeys.
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public string Key = string.Empty;
}
