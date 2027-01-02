using System.Numerics;
using static Content.Client._WG.AsfWatch.WGWatchSurface;
using static Robust.Client.UserInterface.Controls.Label.AlignMode;

namespace Content.Client._WG.AsfWatch;

public sealed partial class WGWatchWindow
{
    /// <summary>The Vanguard's wing beside both instruments: the course as bearings and ranges, and this window's fixes.</summary>
    private void CourseRoll(WGWatchSurface p)
    {
        const string key = "#4b3525", ink = "#4c3020", stock = "#dfc598";
        const int rows = 5;
        p.Type(L("pdv-tape"), 24, 51, 200, 37, Brass, 14, "Barlow");
        p.Type($"{_plot.Legs.Count:00} / {WGWatchPlot.MaxLegs}", 224, 52, 87, 36, White, 10, "Mono", Right);
        p.Type(L("pdv-origin"), 24, 92, 286, 19, Brass, 9, "Mono");
        p.Type(WGWatchPlot.PositionText(_plot.Cursor), 24, 111, 290, 35, White, 15, "Mono");
        p.Button(L("leg"), 24, 151, 142, 32, AddLeg, Brass, Dark);
        p.Button(L("undo"), 172, 151, 141, 32, () =>
        {
            UndoLeg();
            RefreshWing();
        }, key);

        p.Fill(21, 196, 294, 188, stock);
        for (var y = 203; y < 383; y += 15)
        {
            p.Fill(25, y, 5, 6, key);
            p.Fill(305, y, 5, 6, key);
        }
        p.Type(L("pdv-strip"), 40, 199, 253, 28, ink, 9, "Mono");
        p.Fill(39, 227, 255, 1, "#937854");
        if (_plot.Legs.Count == 0)
            p.Type(L("pdv-empty"), 40, 266, 255, 38, ink, 10);
        // Fixes are measured from the sector centre, each leg from the turn before it.
        var first = Math.Max(0, _plot.Legs.Count - rows);
        for (var i = first; i < _plot.Legs.Count; i++)
        {
            var leg = _plot.Legs[i];
            var start = i == 0 ? _plot.Home : _plot.Legs[i - 1];
            var y = 230 + 29 * (i - first);
            var detail = WGWatchPlot.PositionText(leg - start);
            p.Key(38, y, 257, 28, () => SelectPoint(leg), detail);
            p.Type($"{i + 1:00}", 41, y, 40, 28, "#982d21", 11, "Mono");
            p.Type(detail, 84, y, 205, 28, ink, 11, "Mono", Right);
        }

        // The list of fixes lies between the strip and these keys.
        _fixes.Refresh();
        p.Button(L("pdv-mark"), 24, 561, 142, 32, LogFix, key);
        p.Button(L("focus"), 172, 561, 141, 32, () =>
        {
            if (!IsChart)
                Select(true);
            FocusPoint();
        }, key);
        p.Type(L("pdv-local"), 24, 600, 291, 24, Brass, 9, "Plex", Center);
        p.Type(L("pdv-paper"), 24, 624, 289, 24, White, 9, "Plex", Center);
        Notice(p, 598, "#3d2b20");
    }

    private void SelectPoint(Vector2 point)
    {
        _plot.Cursor = point;
        RefreshWing();
    }
}
