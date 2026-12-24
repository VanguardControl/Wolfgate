using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cyborgs;

/// <summary>
/// Set once when a player takes a cyborg chassis: whether that spawn uses the SS13-style cyborg system.
/// The decision stays on the chassis until it is replaced by a new spawn.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGBorgSs13ModeComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Enabled;
}

/// <summary>Helpers for reading a cyborg's fixed SS13-mode decision.</summary>
public static class WGBorgMode
{
    /// <summary>Whether the entity has the SS13-style cyborg behavior enabled.</summary>
    public static bool IsSs13(IEntityManager entMan, EntityUid uid)
    {
        return entMan.TryGetComponent<WGBorgSs13ModeComponent>(uid, out var mode) && mode.Enabled;
    }
}
