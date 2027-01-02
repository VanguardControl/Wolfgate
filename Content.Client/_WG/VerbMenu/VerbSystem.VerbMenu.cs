using Content.Shared.Verbs;
using Robust.Shared.Map;

namespace Content.Client.Verbs;

public sealed partial class VerbSystem
{
    /// <summary>What the player may see in the entity menu, for opening it and for keeping an entity listed.</summary>
    public MenuVisibility WgMenuVisibility(EntityUid player, MapCoordinates at)
    {
        var ev = new MenuVisibilityEvent
        {
            TargetPos = at,
            Visibility = _eyeManager.CurrentEye.DrawFov ? Visibility : Visibility | MenuVisibility.NoFov,
        };

        RaiseLocalEvent(player, ref ev);
        return ev.Visibility;
    }
}
