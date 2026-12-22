using Robust.Shared.GameStates;

namespace Content.Shared._WG.ActionLayouts;

/// <summary>
/// Remembers the order each player keeps this body's action bar in. Bodies with the same <see cref="Key"/> share one
/// order per player.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGActionLayoutComponent : Component
{
    /// <summary>
    /// What the order is saved under, at most <see cref="WGActionLayoutRules.MaxKeyLength"/> characters. Orders are
    /// only saved for keys that some entity prototype sets. A renamed key needs an entry in
    /// WGLegacyPrototypeIds.ActionLayoutKeys.
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public string Key = string.Empty;
}
