using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client.Shuttles.UI;

public partial class ShuttleNavControl
{
    internal Action<DrawingHandleScreen>? WatchFace;
    private bool _watchTools;
    internal float WatchRange => ActualRadarRange;

    internal void WatchZoom(float amount) =>
        ActualRadarRange = Math.Clamp(ActualRadarRange * amount, WorldMinRange, WorldMaxRange);

    internal void WatchCentre()
    {
        Offset = TargetOffset = Vector2.Zero;
        _wasPanned = false;
        if (_wgRadarOrigin is { } origin)
            _coordinates = origin;
    }

    /// <summary>Shows or hides the ordinary radar's own buttons. Called on every state, so an open bank keeps its choices.</summary>
    internal void WatchTools(bool show)
    {
        _watchTools = show;
        if (!show)
        {
            _angleFollow = false;
            _azimuthMode = RadarAzimuthMode.Off;
        }

        if (_radarModeButtons != null)
            _radarModeButtons.Visible = show;
        if (_wgWaypointButton != null)
            _wgWaypointButton.Visible = show;
        if (_wgTerrainButton != null)
            _wgTerrainButton.Visible = show;
        if (!show && _wgWaypointPanel != null)
        {
            _wgWaypointPanel.Visible = false;
            _wgWaypointPanel.CancelPick();
            if (_wgWaypointButton != null)
                _wgWaypointButton.Pressed = false;
        }
    }
}
