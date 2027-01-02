using System.Numerics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Lab;

/// <summary>
/// The seven-sided picture of a mind. A reading grows out of the middle and stays soft at the edges; the server only ever
/// sends seven coarse values, so all the movement is made here and means nothing.
/// </summary>
public sealed class WGPatientPlot : Control
{
    private static readonly Color Back = Color.FromHex("#0E0F19");
    private static readonly Color Grid = Color.FromHex("#2A2E48");
    private static readonly Color Ink = Color.FromHex("#98A3C4");
    private static readonly Color Cyan = Color.FromHex("#8CE6FD");
    private static readonly Color White = Color.FromHex("#F3F7FB");

    /// <summary>How quickly the shape reaches a reading: about nine tenths of the way in two seconds.</summary>
    private const float Pace = 1.15f;

    /// <summary>The cloud round a reading: how far each layer reaches past the value, and how strong it is.</summary>
    private static readonly (float Reach, float Alpha)[] Cloud = { (1.3f, 0.05f), (1.15f, 0.07f), (0.95f, 0.1f), (0.7f, 0.13f) };

    private readonly IConfigurationManager _cfg = IoCManager.Resolve<IConfigurationManager>();
    private readonly Font _font;
    private readonly string[] _names;
    private readonly float[] _shown = new float[WGPatientReading.Axes];
    private readonly Vector2[] _fan = new Vector2[WGPatientReading.Axes + 2];
    private byte[]? _reading;
    private WGPatientScan _scan;
    private int _session = -1;
    private float _time;

    public WGPatientPlot(Font font, string[] names)
    {
        _font = font;
        _names = names;
        MinSize = new Vector2(260, 240);
        RectClipContent = true;
    }

    /// <summary>Takes a new state. With no reading, or a new session, whatever was drawn is gone at once.</summary>
    public void Show(WGPatientMonitorState state)
    {
        if (state.Session != _session || state.Reading == null)
            Array.Clear(_shown);

        _session = state.Session;
        _scan = state.Scan;
        _reading = state.Reading;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var still = _cfg.GetCVar(CCVars.ReducedMotion);
        _time = still ? 0f : _time + args.DeltaSeconds;
        if (_reading is not { } reading)
            return;

        for (var i = 0; i < _shown.Length && i < reading.Length; i++)
        {
            var step = still ? 1f : 1f - MathF.Exp(-args.DeltaSeconds * Pace * (1f + 0.12f * i));
            _shown[i] += (reading[i] - _shown[i]) * step;
        }
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var size = (Vector2) PixelSize;
        handle.DrawRect(new UIBox2(Vector2.Zero, size), Back);

        var line = _font.GetLineHeight(UIScale);
        var middle = size / 2f;
        var radius = Math.Min(size.X * 0.5f / 1.3f, size.Y / 2f - line * 1.7f);
        if (radius <= 8f)
            return;

        for (var ring = 1; ring <= WGPatientReading.Top; ring++)
        {
            Outline(handle, middle, radius * ring / WGPatientReading.Top, Grid);
        }

        for (var i = 0; i < WGPatientReading.Axes; i++)
        {
            handle.DrawLine(middle, middle + Way(i) * radius, Grid);
            if (i >= _names.Length)
                continue;

            // Set outside the corner, on whichever side of it there is room.
            var wide = Across(_names[i]);
            var at = middle + Way(i) * (radius + line * 0.45f);
            var left = MathF.Abs(Way(i).X) < 0.1f ? at.X - wide / 2f : Way(i).X > 0f ? at.X : at.X - wide;
            var top = Way(i).Y < -0.9f ? at.Y - line : Way(i).Y > 0.9f ? at.Y : at.Y - line / 2f;
            handle.DrawString(_font, new Vector2(Math.Clamp(left, 2f, Math.Max(2f, size.X - wide - 2f)), top), _names[i], UIScale, Ink);
        }

        if (_scan == WGPatientScan.Settling)
        {
            // Listening: three rings going out from the middle.
            for (var i = 0; i < 3; i++)
            {
                var life = (_time * 0.45f + i / 3f) % 1f;
                Outline(handle, middle, radius * (0.08f + 0.42f * life), Cyan.WithAlpha(0.5f * (1f - life)));
            }
        }

        if (_reading == null)
            return;

        foreach (var (reach, alpha) in Cloud)
        {
            Shape(middle, radius, reach);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _fan, Cyan.WithAlpha(alpha));
        }

        Shape(middle, radius, 1f);
        for (var i = 1; i < _fan.Length - 1; i++)
        {
            handle.DrawLine(_fan[i], _fan[i + 1], Cyan.WithAlpha(0.7f));
            handle.DrawCircle(_fan[i], 2f * UIScale, White.WithAlpha(0.85f));
        }
    }

    /// <summary>Lays the shown values out round the middle, each drifting a little on its own.</summary>
    private void Shape(Vector2 middle, float radius, float reach)
    {
        _fan[0] = middle;
        for (var i = 0; i < WGPatientReading.Axes; i++)
        {
            var drift = 1f + 0.035f * MathF.Sin(_time * (0.9f + 0.17f * i) + i * 2.1f + reach * 5f);
            _fan[i + 1] = middle + Way(i) * Math.Min(radius, radius * _shown[i] / WGPatientReading.Top * reach * drift);
        }

        _fan[^1] = _fan[1];
    }

    private static void Outline(DrawingHandleScreen handle, Vector2 middle, float radius, Color colour)
    {
        for (var i = 0; i < WGPatientReading.Axes; i++)
        {
            handle.DrawLine(middle + Way(i) * radius, middle + Way(i + 1) * radius, colour);
        }
    }

    /// <summary>The first axis points up and the rest go round clockwise.</summary>
    private static Vector2 Way(int axis)
    {
        var angle = MathF.Tau * axis / WGPatientReading.Axes;
        return new Vector2(MathF.Sin(angle), -MathF.Cos(angle));
    }

    private float Across(string text)
    {
        var wide = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            wide += _font.GetCharMetrics(rune, UIScale)?.Advance ?? 0;
        }

        return wide;
    }
}
