using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;

namespace Content.Client._WG.WithinReach.UI;

/// <summary>A list or a grid of tiles in which only the rows in view exist, however long it is.</summary>
public sealed class WGReachList : Control
{
    private const float RowHeight = 32f;
    private const float TileWidth = 76f;
    private const float TileHeight = 62f;
    private const float TileGap = 4f;
    private const float ScrollStep = 64f;

    private static readonly IReadOnlyList<WGReachRow> NoRows = new List<WGReachRow>();

    private readonly VScrollBar _bar;
    private readonly List<WGReachRowControl> _controls = new();
    private IReadOnlyList<WGReachRow> _rows = NoRows;
    private string? _send;
    private bool _tiles;
    private int _version;
    private bool _arranging;

    /// <summary>A row was clicked, or one of its buttons.</summary>
    public event Action<WGReachRow, WGReachRowPress>? Pressed;

    /// <summary>The mouse went down on a row.</summary>
    public event Action<WGReachRow>? DragStarted;

    /// <summary>Asks whether the mouse, now up, had dragged the row, and drops it if so.</summary>
    public Func<WGReachRow, ScreenCoordinates, bool>? Dropped;

    /// <summary>The rows that exist as controls and are in view.</summary>
    public IEnumerable<WGReachRowControl> Shown
    {
        get
        {
            foreach (var control in _controls)
            {
                if (control.Visible)
                    yield return control;
            }
        }
    }

    /// <summary>How many controls were made for rows.</summary>
    public int Made => _controls.Count;

    public WGReachList()
    {
        HorizontalExpand = true;
        VerticalExpand = true;
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Pass;
        _bar = new VScrollBar { HorizontalAlignment = HAlignment.Right };
        _bar.OnValueChanged += _ =>
        {
            if (!_arranging)
                InvalidateArrange();
        };
        AddChild(_bar);
    }

    /// <param name="send">What the button for one thing of a row says, or null without one.</param>
    public void SetRows(IReadOnlyList<WGReachRow> rows, bool tiles, string? send)
    {
        if (tiles != _tiles)
        {
            _tiles = tiles;
            foreach (var control in _controls)
            {
                control.Orphan();
            }

            _controls.Clear();
            ScrollToTop();
        }

        _rows = rows;
        _send = send;
        _version++;
        InvalidateArrange();
    }

    public void ScrollToTop()
    {
        _bar.Value = 0;
    }

    internal void Press(WGReachRow row, WGReachRowPress press) => Pressed?.Invoke(row, press);

    internal void StartDrag(WGReachRow row) => DragStarted?.Invoke(row);

    internal bool EndDrag(WGReachRow row, ScreenCoordinates at) => Dropped?.Invoke(row, at) ?? false;

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _bar.Measure(availableSize);
        return Vector2.Zero;
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        _arranging = true;
        try
        {
            Layout(finalSize);
        }
        finally
        {
            _arranging = false;
        }

        return finalSize;
    }

    private void Layout(Vector2 size)
    {
        var line = _tiles ? TileHeight + TileGap : RowHeight;
        var width = size.X;
        var columns = Columns(width);
        var total = Lines(columns) * line;
        if (total > size.Y)
        {
            width -= _bar.DesiredSize.X;
            columns = Columns(width);
            total = Lines(columns) * line;
        }

        var scrolls = total > size.Y;
        if (_bar.Visible != scrolls)
            _bar.Visible = scrolls;
        _bar.MaxValue = MathF.Max(total, size.Y);
        _bar.Page = size.Y;
        _bar.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));

        var scroll = scrolls ? _bar.Value : 0f;
        var first = (int) (scroll / line);
        var cell = _tiles
            ? new Vector2((width - TileGap) / columns - TileGap, TileHeight)
            : new Vector2(width, RowHeight);
        var shown = 0;
        for (var index = first * columns; index < _rows.Count; index++)
        {
            var top = index / columns * line - scroll;
            if (top >= size.Y)
                break;

            if (shown == _controls.Count)
            {
                var made = new WGReachRowControl(this, _tiles);
                _controls.Add(made);
                AddChild(made);
            }

            var control = _controls[shown++];
            if (!control.Visible)
                control.Visible = true;
            if (control.Row != _rows[index] || control.Version != _version)
            {
                control.Version = _version;
                control.Display(_rows[index], _send);
            }

            var at = _tiles
                ? new Vector2(TileGap + index % columns * (cell.X + TileGap), top + TileGap)
                : new Vector2(0, top);
            control.Measure(cell);
            control.Arrange(UIBox2.FromDimensions(at, cell));
        }

        for (var i = shown; i < _controls.Count; i++)
        {
            if (_controls[i].Visible)
                _controls[i].Visible = false;
        }
    }

    private int Columns(float width)
    {
        return _tiles ? Math.Max(1, (int) ((width - TileGap) / (TileWidth + TileGap))) : 1;
    }

    private int Lines(int columns)
    {
        return (_rows.Count + columns - 1) / columns;
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        _bar.ValueTarget -= args.Delta.Y * ScrollStep;
        args.Handle();
    }
}
