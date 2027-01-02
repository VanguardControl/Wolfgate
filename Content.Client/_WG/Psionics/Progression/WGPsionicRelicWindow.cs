using System.Numerics;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Progression;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Progression;

/// <summary>The relic's trial: a honeycomb to be made silent, one touch at a time.</summary>
public sealed class WGPsionicRelicWindow : DefaultWindow
{
    /// <summary>Raised with the cell the psion touched.</summary>
    public event Action<int>? OnTouch;

    private readonly WGPsionicRelicCanvas _canvas;
    private readonly Label _touches;

    public WGPsionicRelicWindow()
    {
        Title = Loc.GetString("wg-psionics-relic-title");
        MinSize = new Vector2(420, 500);

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(6),
        };
        box.AddChild(new Label { Text = Loc.GetString("wg-psionics-relic-hint"), HorizontalAlignment = HAlignment.Center });
        _canvas = new WGPsionicRelicCanvas { HorizontalExpand = true, VerticalExpand = true };
        _canvas.OnTouch += cell => OnTouch?.Invoke(cell);
        box.AddChild(_canvas);
        _touches = new Label { HorizontalAlignment = HAlignment.Center, StyleClasses = { "LabelSubText" } };
        box.AddChild(_touches);
        Contents.AddChild(box);
    }

    public void Set(WGPsionicRelicState state)
    {
        _canvas.Set(state.Radius, state.Humming);
        _touches.Text = Loc.GetString(state.Done ? "wg-psionics-relic-silent" : "wg-psionics-relic-touches", ("touches", state.Touches));
    }
}

/// <summary>The honeycomb itself. Humming cells glow; a touch turns a cell and those beside it.</summary>
public sealed class WGPsionicRelicCanvas : Control
{
    public event Action<int>? OnTouch;

    private static readonly Color Quiet = Color.FromHex("#0b1119");
    private static readonly Color Seam = Color.FromHex("#27405c");
    private const float Root3 = 1.7320508f;

    private readonly Vector2[] _hex = new Vector2[6];
    private List<Vector2i> _cells = new();
    private int _radius;
    private ulong _humming;
    private int _hovered = -1;
    private float _time;

    public WGPsionicRelicCanvas()
    {
        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(300, 300);
    }

    public void Set(int radius, ulong humming)
    {
        if (radius != _radius || _cells.Count == 0)
            _cells = WGPsionicRelicPuzzle.Cells(radius);

        _radius = radius;
        _humming = humming;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _time += args.DeltaSeconds;
    }

    /// <summary>The size of one cell, corner to centre, in pixels at scale 1.</summary>
    private float CellSize()
    {
        var across = (2 * _radius + 1) * Root3;
        var down = 3 * _radius + 2;
        return Math.Min(Size.X / across, Size.Y / down) * 0.94f;
    }

    private Vector2 Centre(Vector2i cell, float size)
    {
        return Size / 2f + new Vector2(size * Root3 * (cell.X + cell.Y / 2f), size * 1.5f * cell.Y);
    }

    private int CellAt(Vector2 at)
    {
        var size = CellSize();
        for (var i = 0; i < _cells.Count; i++)
        {
            if ((Centre(_cells[i], size) - at).LengthSquared() <= size * size * 0.72f)
                return i;
        }

        return -1;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        _hovered = CellAt(args.RelativePosition);
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _hovered = -1;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        var cell = CellAt(args.RelativePosition);
        if (cell < 0)
            return;

        OnTouch?.Invoke(cell);
        args.Handle();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var size = CellSize();
        var scale = UIScale;
        var hum = 0.82f + 0.18f * MathF.Sin(_time * 2.4f);
        for (var i = 0; i < _cells.Count; i++)
        {
            var centre = Centre(_cells[i], size) * scale;
            var humming = WGPsionicRelicPuzzle.Hums(_humming, i);
            Hex(centre, size * scale * 0.93f);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _hex,
                humming ? WGPsionics.FieldBlue.WithAlpha(0.3f * hum) : Quiet);
            if (humming)
            {
                Hex(centre, size * scale * 0.5f);
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _hex, WGPsionics.FieldBlue.WithAlpha(0.75f * hum));
                Hex(centre, size * scale * 0.93f);
            }

            var seam = i == _hovered ? Color.White : humming ? WGPsionics.FieldBlue : Seam;
            for (var k = 0; k < 6; k++)
            {
                handle.DrawLine(_hex[k], _hex[(k + 1) % 6], seam);
            }
        }
    }

    private void Hex(Vector2 centre, float size)
    {
        for (var k = 0; k < 6; k++)
        {
            var angle = MathF.PI / 3f * k - MathF.PI / 2f;
            _hex[k] = centre + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * size;
        }
    }
}
