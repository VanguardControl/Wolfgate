using System.Numerics;
using Content.Client.Resources;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Response;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Response;

/// <summary>Draws personal visions, the flash and the global vignette.</summary>
public sealed partial class WGFieldResponseVisionOverlay : Overlay
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceCache _resources = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "WGFieldResponseEyes";
    private static readonly Color Pale = Color.FromHex("#cfe6ff");
    private static readonly Color Deep = Color.FromHex("#0b1624");

    /// <summary>The view height the text sizes were chosen at.</summary>
    private const float DesignHeight = 1080f;
    private const float OpenSeconds = 0.18f;
    private const float CloseSeconds = 0.3f;

    private readonly ShaderInstance _shader;
    private readonly Font _lineFont;
    private readonly Font _orderFont;

    private TimeSpan _eyesStart;
    private float _eyesSeconds;
    private float _eyesPeak;
    private string? _eyesLine;

    private TimeSpan _flashStart;
    private float _flashSeconds;
    private string _orderFirst = string.Empty;
    private string _orderSecond = string.Empty;

    private TimeSpan _veilStart;
    private float _veilSeconds;
    private float _veilPeak;
    private string? _veilLine;

    /// <summary>Reduced motion: nothing flickers, drifts or shakes.</summary>
    public bool Still;

    /// <summary>Dark flashes: the flash of the order is black.</summary>
    public bool Dark;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public WGFieldResponseVisionOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _proto.Index(Shader).InstanceUnique();
        _lineFont = _resources.GetFont("/Fonts/NotoSans/NotoSans-Italic.ttf", 24);
        _orderFont = _resources.GetFont("/Fonts/NotoSans/NotoSans-Bold.ttf", 54);
        ZIndex = 120;
    }

    /// <summary>Eyes open over the view, with or without a line beneath.</summary>
    public void Eyes(float seconds, string? line, float peak = 1f)
    {
        _eyesStart = _timing.RealTime;
        _eyesSeconds = Math.Max(0.8f, seconds);
        _eyesPeak = peak;
        _eyesLine = line;
    }

    /// <summary>The order: the flash, the eyes and a two-part warning.</summary>
    public void Silence(float seconds, string first, string second)
    {
        _flashStart = _timing.RealTime;
        _flashSeconds = Math.Max(2f, seconds);
        _orderFirst = first;
        _orderSecond = second;
        Eyes(_flashSeconds, null);
    }

    /// <summary>The edges of the view cool for a while, and a line may sit on it.</summary>
    public void Veil(float seconds, float peak, string? line)
    {
        if (Since(_veilStart) < _veilSeconds && peak < _veilPeak)
            return;

        _veilStart = _timing.RealTime;
        _veilSeconds = Math.Max(1f, seconds);
        _veilPeak = peak;
        _veilLine = line;
    }

    private float Since(TimeSpan start) => (float) (_timing.RealTime - start).TotalSeconds;

    private static float Rise(float t, float seconds) => Math.Clamp(t / seconds, 0f, 1f);

    /// <summary>0 to 1 and back over a span: in over <paramref name="rise"/>, out over <paramref name="fall"/>.</summary>
    private static float Envelope(float t, float seconds, float rise, float fall)
    {
        if (t < 0f || t >= seconds)
            return 0f;

        return Math.Min(Rise(t, rise), Rise(seconds - t, fall));
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return Since(_eyesStart) < _eyesSeconds || Since(_flashStart) < _flashSeconds || Since(_veilStart) < _veilSeconds;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var bounds = args.ViewportBounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        var eyesT = Since(_eyesStart);
        var flashT = Since(_flashStart);
        var veilT = Since(_veilStart);
        var ordering = flashT < _flashSeconds;

        var shown = Envelope(eyesT, _eyesSeconds, 0.1f, CloseSeconds);
        var open = Still ? (shown > 0f ? 1f : 0f) : Envelope(eyesT, _eyesSeconds, OpenSeconds, CloseSeconds);
        // A shutter eases; it does not slide.
        open = 1f - (1f - open) * (1f - open);

        var flash = 0f;
        if (ordering)
            flash = flashT < 0.3f ? 1f : MathF.Exp(-(flashT - 0.3f) * 1.6f);

        var veil = Envelope(veilT, _veilSeconds, 1f, 1.5f) * _veilPeak;
        if (shown > 0f)
            veil = Math.Max(veil, shown * 0.55f);

        _shader.SetParameter("open", open);
        _shader.SetParameter("strength", shown * _eyesPeak);
        _shader.SetParameter("veil", veil);
        _shader.SetParameter("flash", flash);
        _shader.SetParameter("time", (float) (_timing.RealTime.TotalSeconds % 600.0));
        _shader.SetParameter("aspect", bounds.Width / (float) bounds.Height);
        _shader.SetParameter("tint", WGPsionics.FieldBlue);
        _shader.SetParameter("still", Still);
        _shader.SetParameter("dark", Dark);

        var handle = args.ScreenHandle;
        handle.UseShader(_shader);
        handle.DrawRect(bounds, Color.White);
        handle.UseShader(null);

        var scale = bounds.Height / DesignHeight;
        var centre = bounds.Left + bounds.Width / 2f;

        if (ordering)
        {
            // On a white flash the words are dark until it clears.
            var ink = Dark ? Pale : Color.InterpolateBetween(Pale, Deep, Math.Clamp(flash * 1.4f, 0f, 1f));
            var first = Envelope(flashT - 0.45f, _flashSeconds - 0.45f, 0.25f, 0.6f);
            var second = Envelope(flashT - 1.25f, _flashSeconds - 1.25f, 0.08f, 0.6f);
            Centred(handle, _lineFont, _orderFirst, centre, bounds.Top + bounds.Height * 0.55f, scale, ink.WithAlpha(first));

            var shake = Vector2.Zero;
            if (!Still && flashT is > 1.25f and < 1.7f)
                shake = new Vector2(MathF.Sin(flashT * 91f), MathF.Cos(flashT * 77f)) * 4f * scale;

            Centred(handle, _orderFont, _orderSecond, centre + shake.X, bounds.Top + bounds.Height * 0.61f + shake.Y, scale, ink.WithAlpha(second));
        }
        else if (_eyesLine != null && shown > 0f)
        {
            var alpha = Envelope(eyesT - 0.3f, _eyesSeconds - 0.3f, 0.3f, CloseSeconds);
            Centred(handle, _lineFont, _eyesLine, centre, bounds.Top + bounds.Height * 0.55f, scale, Pale.WithAlpha(alpha));
        }

        if (_veilLine != null && veilT < _veilSeconds)
        {
            var alpha = Envelope(veilT - 0.8f, _veilSeconds - 0.8f, 0.8f, 1.2f);
            Centred(handle, _lineFont, _veilLine, centre, bounds.Top + bounds.Height * 0.7f, scale, Pale.WithAlpha(alpha));
        }
    }

    private static void Centred(DrawingHandleScreen handle, Font font, string text, float x, float y, float scale, Color colour)
    {
        if (colour.A <= 0.01f || text.Length == 0)
            return;

        var size = handle.GetDimensions(font, text, scale);
        handle.DrawString(font, new Vector2(x - size.X / 2f, y), text, scale, colour);
    }
}
