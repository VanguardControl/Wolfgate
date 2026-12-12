using Content.Client._WG.Administration.RadarTeleport;
using Robust.Shared.Input;

namespace Content.Client.Shuttles.UI;

public sealed partial class RadarConsoleWindow
{
    /// <summary>Set by a press on the scanner and spent by the one teleport it makes.</summary>
    private bool _wgGhostTeleportArmed;

    /// <summary>
    /// A ghost's click on the plain mass scanner teleports it there (#1518), once per press: the scanner repeats its
    /// click while the button is held, for the gun consoles' autofire, and again on release.
    /// </summary>
    private void WgAttachGhostTeleport()
    {
        var teleport = IoCManager.Resolve<IEntityManager>().System<RadarTeleportSystem>();
        RadarScreen.OnKeyBindDown += args =>
        {
            if (args.Function == EngineKeyFunctions.UIClick)
                _wgGhostTeleportArmed = true;
        };
        RadarScreen.OnRadarClick += coords =>
        {
            if (!_wgGhostTeleportArmed)
                return;

            _wgGhostTeleportArmed = false;
            teleport.RequestGhostTeleport(coords);
        };
    }
}
