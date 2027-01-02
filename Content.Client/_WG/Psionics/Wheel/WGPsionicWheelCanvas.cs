using System.Numerics;
using Content.Client.Resources;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Wheel;

/// <summary>
/// The honeycomb itself. It draws every cell of the page being shown, the centre of the Powers page as the gauge of
/// Holds, and knows which cell the pointer is on.
/// </summary>
public sealed partial class WGPsionicWheelCanvas : Control
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IResourceCache _cache = default!;

    /// <summary>A cell's size from centre to corner, in interface units.</summary>
    public const float CellRadius = 42f;

    private const float CellGap = 2.5f;
    private const float Border = 12f;
    private const float IconSize = 64f;
    private const float OpenSeconds = 0.12f;
    private const float FlipSeconds = 0.16f;
    private const float Sqrt3 = 1.7320508f;
    private const float Third = MathF.PI / 3f;

    /// <summary>How far in from its corners a gauge edge starts, so the six read apart.</summary>
    private const float EdgeGap = 0.14f;

    /// <summary>The most pips a cell shows; no power costs more than the full hex.</summary>
    private const int MostPips = WGPsionicHolds.FullHex;

    private static readonly Color Fill = Color.FromHex("#080c12");
    private static readonly Color Grey = Color.FromHex("#565e6a");
    private static readonly Color Faint = Color.FromHex("#141e2c");
    private static readonly Color White = Color.FromHex("#e2f0ff");
    private static readonly Color Unusable = new(0.5f, 0.52f, 0.58f, 0.7f);

    private readonly WGPsionicWheelView _view;
    private readonly Vector2[] _quad = new Vector2[4];
    private readonly Vector2[] _strainArc = new Vector2[WGStrainRing.VertexCount];
    private readonly Vector2[] _hex = new Vector2[6];
    private readonly Vector2[] _fan = new Vector2[10];
    private readonly Font _font;
    private TimeSpan _opened;
    private TimeSpan _flipped;
    private float _seenProgress;
    private TimeSpan _seenProgressAt;

    /// <summary>The cell under the pointer, if any.</summary>
    public WGPsionicWheelCell? Hovered { get; private set; }

    /// <summary>A cell was clicked.</summary>
    public event Action<WGPsionicWheelCell>? Pressed;

    /// <summary>A click landed between the cells, or it was a right click.</summary>
    public event Action? Missed;

    public WGPsionicWheelCanvas(WGPsionicWheelView view)
    {
        IoCManager.InjectDependencies(this);
        _view = view;
        _font = _cache.GetFont("/Fonts/NotoSans/NotoSans-Bold.ttf", 13);
        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(8f * CellRadius + 2f * Border, 5f * Sqrt3 * CellRadius + 2f * Border);
        HorizontalAlignment = HAlignment.Center;
    }

    /// <summary>The wheel was just opened: the cells grow in.</summary>
    public void Opened()
    {
        _opened = _timing.RealTime;
    }

    /// <summary>The page was just changed: the cells turn over.</summary>
    public void Flipped()
    {
        _flipped = _timing.RealTime;
    }

    /// <summary>The cell at a point given from this control's corner, in interface units.</summary>
    public WGPsionicWheelCell? CellAt(Vector2 local)
    {
        var axial = WGPsionicWheelLayout.Pick((local - Size / 2f) / CellRadius);
        return WGPsionicWheelLayout.TryCell(axial, out var ring, out var index) ? _view.Find(ring, index) : null;
    }

    /// <summary>The cell the pointer is on now, wherever it last moved.</summary>
    public WGPsionicWheelCell? CellUnderPointer()
    {
        return CellAt(UserInterfaceManager.MousePositionScaled.Position - GlobalPosition);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Hovered = CellUnderPointer();
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function == EngineKeyFunctions.UIRightClick)
        {
            args.Handle();
            Missed?.Invoke();
            return;
        }

        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        args.Handle();
        if (CellAt(args.RelativePosition) is { } cell)
            Pressed?.Invoke(cell);
        else
            Missed?.Invoke();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (_view.Psion is not { } psion)
            return;

        var now = _timing.RealTime;
        var grow = 1f;
        var fade = 1f;
        var squash = 1f;
        if (!_view.ReducedMotion)
        {
            var opened = Ease((float) (now - _opened).TotalSeconds / OpenSeconds);
            grow = 0.82f + 0.18f * opened;
            fade = opened;
            squash = 0.15f + 0.85f * Ease((float) (now - _flipped).TotalSeconds / FlipSeconds);
        }

        var centre = PixelSize / 2f;
        var radius = CellRadius * UIScale * grow;
        var accent = _view.Page == WGPsionicWheelPage.Undercurrent ? psion.Colour : WGPsionics.FieldBlue;
        foreach (var cell in _view.Cells)
        {
            var offset = WGPsionicWheelLayout.Centre(cell.Axial) * radius;
            DrawCell(handle, cell, psion, centre + new Vector2(offset.X * squash, offset.Y), radius, squash, fade, accent);
        }
    }

    private void DrawCell(
        DrawingHandleScreen handle,
        WGPsionicWheelCell cell,
        WGPsionComponent psion,
        Vector2 at,
        float radius,
        float squash,
        float fade,
        Color accent)
    {
        var scale = UIScale;
        var hovered = cell == Hovered;
        var drawn = radius - CellGap * scale;
        if (cell.Power is not { } power)
        {
            Rim(handle, at, drawn, 1.5f * scale, squash, Color.InterpolateBetween(Faint, accent, hovered ? 0.6f : 0.3f).WithAlpha(0.8f * fade));
            return;
        }

        var usable = _view.Usable(cell);
        var toggled = cell.ActionComp is { Toggled: true };
        var gauge = _view.Page == WGPsionicWheelPage.Powers && cell.Ring == WGPsionicWheelRing.Centre;
        Corners(at, drawn, squash, _hex);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _hex,
            Color.InterpolateBetween(Fill, accent, hovered ? 0.16f : toggled ? 0.08f : 0f).WithAlpha(0.94f * fade));

        if (gauge)
        {
            DrawGauge(handle, psion, at, drawn, squash, fade);
            WGStrainRing.Paint(handle, _strainArc, psion, at, drawn * 0.72f, scale, squash, fade);
        }
        else
        {
            var rim = hovered || toggled ? accent : Color.InterpolateBetween(Faint, accent, usable ? 0.5f : 0.2f);
            Rim(handle, at, drawn, (hovered ? 3f : 2f) * scale, squash, rim.WithAlpha(fade));
            if (toggled)
                Rim(handle, at, drawn - 5f * scale, 1.2f * scale, squash, accent.WithAlpha(0.7f * fade));
        }

        var texture = toggled && cell.IconOn != null ? cell.IconOn : cell.Icon;
        if (texture != null)
        {
            var size = new Vector2(IconSize * squash, IconSize) * (radius / CellRadius);
            var tint = usable ? Color.White : Unusable;
            handle.DrawTextureRect(texture, UIBox2.FromDimensions(at - size / 2f, size), tint.WithAlpha(tint.A * fade));
        }

        DrawCooldown(handle, cell, at, drawn, squash, fade);
        if (!gauge)
            DrawPips(handle, power, psion, at, drawn, squash, fade, accent);
    }

    /// <summary>The centre of the Powers page: its six edges are the Holds, as on the gauge among the alerts.</summary>
    private void DrawGauge(DrawingHandleScreen handle, WGPsionComponent psion, Vector2 at, float radius, float squash, float fade)
    {
        var scale = UIScale;
        var capacity = psion.BurnoutRemaining > 0f ? WGPsionicHolds.Capacity(psion.PrimaryDepth) : psion.UsableCapacity;
        var shut = _view.Shut;
        var progress = Progress(psion);
        var drawing = psion.DrawRate > 0f;
        // Lit edges glow brighter while the psion is Still, and breathe unless motion is reduced.
        var glow = 0.75f;
        if (psion.Still)
        {
            glow = _view.ReducedMotion
                ? 1f
                : 0.9f + 0.1f * MathF.Sin((float) _timing.RealTime.TotalSeconds * 2.4f);
        }

        for (var i = 0; i < WGPsionicHolds.FullHex; i++)
        {
            if (shut)
            {
                Edge(handle, at, radius, squash, i, 0f, 1f, 3f * scale, (i < capacity ? Grey : Faint).WithAlpha(fade));
                continue;
            }

            if (i < psion.Debt)
            {
                // The borrowed edge being paid back shortens as it goes.
                var paid = drawing && i == psion.Debt - 1 ? progress : 0f;
                Edge(handle, at, radius, squash, i, 0f, 1f, 3f * scale, WGPsionics.FieldBlueDim.WithAlpha(fade));
                Lit(handle, at, radius, squash, i, paid, 1f, WGPsionics.Blood, fade, false);
                continue;
            }

            if (i >= capacity)
            {
                Edge(handle, at, radius, squash, i, 0f, 1f, 2f * scale, Faint.WithAlpha(fade));
                continue;
            }

            Edge(handle, at, radius, squash, i, 0f, 1f, 3f * scale, WGPsionics.FieldBlueDim.WithAlpha(fade));
            if (i < psion.Debt + psion.Holds)
                Lit(handle, at, radius, squash, i, 0f, 1f, WGPsionics.FieldBlue, fade * glow, true);
            else if (drawing && psion.Debt == 0 && i == psion.Holds)
                Lit(handle, at, radius, squash, i, 0f, progress, WGPsionics.FieldBlue, fade * glow, true);
        }
    }

    /// <summary>How far the edge being drawn has lit, carried forward between the server's updates so it grows smoothly.</summary>
    private float Progress(WGPsionComponent psion)
    {
        var now = _timing.RealTime;
        if (!MathHelper.CloseTo(psion.Progress, _seenProgress))
        {
            _seenProgress = psion.Progress;
            _seenProgressAt = now;
        }

        if (_view.ReducedMotion || psion.DrawRate <= 0f)
            return Math.Clamp(psion.Progress, 0f, 1f);

        return Math.Clamp(psion.Progress + psion.DrawRate * (float) (now - _seenProgressAt).TotalSeconds, 0f, 1f);
    }

    /// <summary>What a power costs, as small hexes along the cell's bottom edge, with a larger one for "every Hold you carry".</summary>
    private void DrawPips(
        DrawingHandleScreen handle,
        WGPsionicPowerPrototype power,
        WGPsionComponent psion,
        Vector2 at,
        float radius,
        float squash,
        float fade,
        Color accent)
    {
        var all = power.SpendsAll || power.SpendsAllOnSpot;
        var pips = Math.Clamp(_view.Cost(power), 0, MostPips);
        var count = pips + (all ? 1 : 0);
        if (count == 0)
            return;

        var scale = UIScale;
        var size = 3f * scale;
        var step = 7.5f * scale * squash;
        var y = at.Y + radius * Sqrt3 / 2f;
        var left = at.X - (count - 1) / 2f * step - (all ? size * 0.4f * squash : 0f);
        var width = (count - 1) * step + (all ? size * 0.8f * squash : 0f) + size * 3.4f * squash;
        handle.DrawRect(UIBox2.FromDimensions(new Vector2(left - size * 1.7f * squash, y - size * 1.7f), new Vector2(width, size * 3.4f)),
            Fill.WithAlpha(0.92f * fade));

        var borrowable = psion.OverdrawArmed && WGEsperInterference.CanBorrow(psion.Interference) ? Math.Max(0, WGPsionicWheelLayout.AssumedOverdraw - psion.Debt) : 0;
        for (var i = 0; i < pips; i++)
        {
            var spot = new Vector2(left + i * step, y);
            if (i < psion.Holds)
            {
                Corners(spot, size, squash, _hex);
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _hex, WGPsionics.FieldBlue.WithAlpha(fade));
            }
            else if (i - psion.Holds < borrowable)
            {
                Corners(spot, size, squash, _hex);
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _hex, WGPsionics.Blood.WithAlpha(fade));
            }
            else
            {
                Rim(handle, spot, size, 1.2f * scale, squash, Color.InterpolateBetween(Faint, accent, 0.7f).WithAlpha(fade));
            }
        }

        if (!all)
            return;

        var mark = new Vector2(left + pips * step + size * 0.8f * squash, y);
        if (power.SpendsAll)
        {
            Corners(mark, size * 1.6f, squash, _hex);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _hex, accent.WithAlpha(fade));
            Corners(mark, size * 0.6f, squash, _hex);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _hex, Fill.WithAlpha(fade));
        }
        else
        {
            Rim(handle, mark, size * 1.6f, 1.3f * scale, squash, accent.WithAlpha(fade));
        }
    }

    /// <summary>What is left of an action's cooldown: a shade that sweeps off the cell, and the seconds while there are any.</summary>
    private void DrawCooldown(DrawingHandleScreen handle, WGPsionicWheelCell cell, Vector2 at, float radius, float squash, float fade)
    {
        if (cell.ActionComp?.Cooldown is not { } cooldown)
            return;

        var whole = (cooldown.End - cooldown.Start).TotalSeconds;
        var left = (cooldown.End - _view.Now).TotalSeconds;
        if (whole <= 0 || left <= 0)
            return;

        var scale = UIScale;
        Wedge(handle, at, radius - 2f * scale, squash, Math.Clamp((float) (left / whole), 0f, 1f), Color.Black.WithAlpha(0.55f * fade));
        if (left < 1)
            return;

        var text = ((int) Math.Ceiling(left)).ToString();
        var size = handle.GetDimensions(_font, text, scale);
        handle.DrawString(_font, at - size / 2f, text, scale, White.WithAlpha(fade));
    }

    private static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return 1f - (1f - t) * (1f - t);
    }

    /// <summary>A corner of a flat-topped hex. Corner 0 points right and they go round clockwise.</summary>
    private static Vector2 Corner(Vector2 centre, float radius, float squash, int corner)
    {
        var angle = corner * Third;
        return centre + new Vector2(MathF.Cos(angle) * radius * squash, MathF.Sin(angle) * radius);
    }

    private static void Corners(Vector2 centre, float radius, float squash, Vector2[] into)
    {
        for (var i = 0; i < 6; i++)
        {
            into[i] = Corner(centre, radius, squash, i);
        }
    }

    /// <summary>The outline of a hex, this thick, inside its radius.</summary>
    private void Rim(DrawingHandleScreen handle, Vector2 centre, float radius, float width, float squash, Color colour)
    {
        for (var i = 0; i < 6; i++)
        {
            _quad[0] = Corner(centre, radius, squash, i);
            _quad[1] = Corner(centre, radius, squash, i + 1);
            _quad[2] = Corner(centre, radius - width, squash, i + 1);
            _quad[3] = Corner(centre, radius - width, squash, i);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _quad, colour);
        }
    }

    /// <summary>Part of one edge of the gauge. Edge 0 is the top and they go round clockwise.</summary>
    private void Edge(
        DrawingHandleScreen handle,
        Vector2 centre,
        float radius,
        float squash,
        int edge,
        float from,
        float to,
        float width,
        Color colour,
        float lift = 0f)
    {
        if (to <= from)
            return;

        var first = edge + 4;
        var start = EdgeGap + (1f - 2f * EdgeGap) * from;
        var end = EdgeGap + (1f - 2f * EdgeGap) * to;
        var outerA = Corner(centre, radius + lift, squash, first);
        var outerB = Corner(centre, radius + lift, squash, first + 1);
        var innerA = Corner(centre, radius - width - lift, squash, first);
        var innerB = Corner(centre, radius - width - lift, squash, first + 1);
        _quad[0] = Vector2.Lerp(outerA, outerB, start);
        _quad[1] = Vector2.Lerp(outerA, outerB, end);
        _quad[2] = Vector2.Lerp(innerA, innerB, end);
        _quad[3] = Vector2.Lerp(innerA, innerB, start);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _quad, colour);
    }

    /// <summary>A lit edge: a soft halo, the edge itself and, on a Hold, a pale core.</summary>
    private void Lit(
        DrawingHandleScreen handle,
        Vector2 centre,
        float radius,
        float squash,
        int edge,
        float from,
        float to,
        Color colour,
        float alpha,
        bool core)
    {
        var scale = UIScale;
        Edge(handle, centre, radius, squash, edge, from, to, 4f * scale, colour.WithAlpha(0.22f * alpha), 2.5f * scale);
        Edge(handle, centre, radius, squash, edge, from, to, 4f * scale, colour.WithAlpha(alpha));
        if (core)
            Edge(handle, centre, radius - 1.4f * scale, squash, edge, from, to, 1.2f * scale, White.WithAlpha(0.8f * alpha));
    }

    /// <summary>Shades this share of a hex, clockwise from the top.</summary>
    private void Wedge(DrawingHandleScreen handle, Vector2 centre, float radius, float squash, float share, Color colour)
    {
        if (share <= 0f)
            return;

        var start = -MathF.PI / 2f;
        var end = start + MathF.Tau * share;
        var count = 0;
        _fan[count++] = centre;
        _fan[count++] = Boundary(centre, radius, squash, start);
        for (var corner = -1; corner < 5; corner++)
        {
            var angle = corner * Third;
            if (angle > start && angle < end)
                _fan[count++] = Corner(centre, radius, squash, corner);
        }

        _fan[count++] = Boundary(centre, radius, squash, end);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, new ReadOnlySpan<Vector2>(_fan, 0, count), colour);
    }

    /// <summary>The point of a flat-topped hex's outline in a direction from its centre.</summary>
    private static Vector2 Boundary(Vector2 centre, float radius, float squash, float angle)
    {
        var within = angle % Third;
        if (within < 0f)
            within += Third;

        var reach = radius * (Sqrt3 / 2f) / MathF.Cos(within - Third / 2f);
        return centre + new Vector2(MathF.Cos(angle) * reach * squash, MathF.Sin(angle) * reach);
    }
}
