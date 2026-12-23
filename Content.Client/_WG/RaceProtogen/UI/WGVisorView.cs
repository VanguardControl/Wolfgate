using System.Numerics;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceProtogen.UI;

/// <summary>The visor on the head, large, from the front and both sides. It blinks and moves as it will in play.</summary>
public sealed partial class WGVisorView : Control
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    // Facings in the order they are drawn: east, south, west, so the front is in the middle. The rows under the head are left out.
    private static readonly int[] Facings = { 2, 0, 3 };
    private const int Rows = 24;
    private const int Gap = 2;

    private readonly WGVisorHeadPrototype _head;
    private WGVisorPicture? _picture;
    private Color _skin = Color.White;

    public WGVisorView(WGVisorHeadPrototype head)
    {
        IoCManager.InjectDependencies(this);
        _head = head;
        MinSize = new Vector2((WGVisorRaster.Size + Gap) * Facings.Length, Rows) * 4;
    }

    /// <summary>Shows a visor in a mood, or the bare head without one.</summary>
    public void Show(WGVisorDesign? design, WGVisorMoodPrototype mood, Color skin)
    {
        _skin = skin;
        _picture = design == null ? null : WGVisorRaster.Draw(design, mood, _head, _prototypes, _cfg.GetCVar(CCVars.ReducedMotion));
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var across = (WGVisorRaster.Size + Gap) * Facings.Length - Gap;
        var pixel = Math.Max(1, Math.Min(PixelWidth / across, PixelHeight / Rows));
        var corner = new Vector2((PixelWidth - across * pixel) / 2, (PixelHeight - Rows * pixel) / 2);
        var frame = _picture == null ? 0 : Frame(_picture);
        for (var i = 0; i < Facings.Length; i++)
        {
            var origin = corner + new Vector2(i * (WGVisorRaster.Size + Gap) * pixel, 0);
            DrawHead(handle, origin, pixel, Facings[i]);
            if (_picture == null)
                continue;

            DrawSheet(handle, origin, pixel, Facings[i], _picture.Lit[frame]);
            DrawSheet(handle, origin, pixel, Facings[i], _picture.Glow[frame]);
        }
    }

    private int Frame(WGVisorPicture picture)
    {
        var length = 0f;
        foreach (var delay in picture.Delays)
        {
            length += delay;
        }

        var time = (float) (_timing.RealTime.TotalSeconds % length);
        for (var i = 0; i < picture.Delays.Count; i++)
        {
            time -= picture.Delays[i];
            if (time < 0f)
                return i;
        }

        return 0;
    }

    private void DrawHead(DrawingHandleScreen handle, Vector2 origin, int pixel, int facing)
    {
        var rows = facing == 0 ? _head.Front : _head.Side;
        for (var y = 0; y < rows.Count && y * 2 < Rows; y++)
        {
            for (var x = 0; x < rows[y].Length; x++)
            {
                if (rows[y][facing == 3 ? rows[y].Length - 1 - x : x] != '#')
                    continue;

                // Darker towards the bottom, so it reads as round.
                var shade = 0.6f - 0.03f * y;
                handle.DrawRect(Box(origin, pixel, x * 2, y * 2, 2), new Color(_skin.R * shade, _skin.G * shade, _skin.B * shade));
            }
        }
    }

    private static void DrawSheet(DrawingHandleScreen handle, Vector2 origin, int pixel, int facing, byte[] sheet)
    {
        for (var y = 0; y < Rows; y++)
        {
            for (var x = 0; x < WGVisorRaster.Size; x++)
            {
                var index = BodyRigRules.PixelIndex(WGVisorRaster.Size, facing, x, y);
                if (sheet[index + 3] > 0)
                    handle.DrawRect(Box(origin, pixel, x, y, 1), new Color(sheet[index], sheet[index + 1], sheet[index + 2]));
            }
        }
    }

    private static UIBox2 Box(Vector2 origin, int pixel, int x, int y, int size)
    {
        return UIBox2.FromDimensions(origin + new Vector2(x, y) * pixel, new Vector2(size * pixel, size * pixel));
    }
}

/// <summary>A button that shows a glyph or an outline as pixels.</summary>
public sealed class WGVisorShapeButton : Control
{
    private readonly List<string> _rows;

    /// <summary>Whether it is the one in use.</summary>
    public bool Picked;

    public Action? OnPicked;

    public WGVisorShapeButton(List<string> rows, string name)
    {
        _rows = rows;
        ToolTip = name;
        MouseFilter = MouseFilterMode.Stop;
        SetSize = new Vector2(34, 34);
    }

    /// <summary>The rows of an outline as the front of a visor has them.</summary>
    public static List<string> RowsOf(WGVisorOutlinePrototype outline)
    {
        const int width = 14, height = 12;
        var rows = new List<string>();
        for (var y = 0; y < height; y++)
        {
            var row = new char[width];
            for (var x = 0; x < width; x++)
            {
                row[x] = WGVisorRaster.InOutline(outline, (x + 0.5f) * 2 / width - 1f, (y + 0.5f) * 2 / height - 1f, 0) ? '#' : '.';
            }

            rows.Add(new string(row));
        }

        return rows;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        UserInterfaceManager.ClickSound();
        OnPicked?.Invoke();
        args.Handle();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var hovered = UserInterfaceManager.CurrentlyHovered == this;
        handle.DrawRect(PixelSizeBox, Picked ? Color.FromHex("#2f5b63") : hovered ? Color.FromHex("#3a3f48") : Color.FromHex("#23262c"));
        if (_rows.Count == 0)
        {
            handle.DrawLine(new Vector2(PixelWidth * 0.3f, PixelHeight * 0.7f), new Vector2(PixelWidth * 0.7f, PixelHeight * 0.3f), Color.Gray);
            return;
        }

        var width = _rows[0].Length;
        var pixel = Math.Max(1, Math.Min((PixelWidth - 6) / width, Math.Min((PixelHeight - 6) / _rows.Count, (int) (5 * UIScale))));
        var corner = new Vector2((PixelWidth - width * pixel) / 2, (PixelHeight - _rows.Count * pixel) / 2);
        for (var y = 0; y < _rows.Count; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (_rows[y][x] == '#')
                    handle.DrawRect(UIBox2.FromDimensions(corner + new Vector2(x, y) * pixel, new Vector2(pixel, pixel)), Picked ? Color.White : Color.LightGray);
            }
        }
    }
}
