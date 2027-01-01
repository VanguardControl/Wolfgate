using System.Numerics;
using Content.Shared._WG.PlayerPanel.Inventory;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._WG.PlayerPanel.Inventory;

/// <summary>One line of the list of what they carry.</summary>
/// <param name="Item">The thing it stands for; null for the floor and for a line of text.</param>
/// <param name="Detail">Secondary words at the right end, such as how many things are in it.</param>
/// <param name="Drop">Where something dropped on it goes.</param>
/// <param name="Opens">Whether it can be opened, and <paramref name="IsOpen"/> whether it is.</param>
/// <param name="More">Set on the line that asks for more rows: the thing they are in, invalid for the floor.</param>
public sealed record WGCarriedRow(int Depth, WGCarriedItem? Item, string Title, string Detail, WGCarriedDrop? Drop, bool Opens = false, bool IsOpen = false,
    bool Floor = false, NetEntity? More = null);

/// <summary>
/// What they carry, as a tree. However long it is, only the rows in view exist as controls.
/// </summary>
public sealed class WGCarriedList : Control
{
    public const float RowHeight = 28;
    private const float ScrollStep = 2 * RowHeight;

    private readonly VScrollBar _bar = new() { HorizontalAlignment = HAlignment.Right };
    private readonly List<WGCarriedRowControl> _controls = new();
    private readonly WGCarriedLooks _looks;
    private List<WGCarriedRow> _rows = new();
    private NetEntity? _picked;
    private int _version;
    private bool _arranging;

    /// <summary>A row was clicked, or its arrow.</summary>
    public event Action<WGCarriedRow, bool>? OnPressed;

    /// <summary>The mouse went down on a row that stands for something.</summary>
    public event Action<WGCarriedItem>? OnGrabbed;

    /// <summary>The mouse was let go of after that, wherever it is by then.</summary>
    public event Action<GUIBoundKeyEventArgs>? OnLetGo;

    public IReadOnlyList<WGCarriedRow> Rows => _rows;

    /// <summary>How many controls were made for rows, for tests.</summary>
    public int Made => _controls.Count;

    public WGCarriedList(WGCarriedLooks looks)
    {
        _looks = looks;
        HorizontalExpand = true;
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Pass;
        _bar.OnValueChanged += _ =>
        {
            if (!_arranging)
                InvalidateArrange();
        };
        AddChild(_bar);
    }

    /// <summary>Shows other rows. Those that say the same as before stay as they are.</summary>
    public void SetRows(List<WGCarriedRow> rows, NetEntity? picked)
    {
        _rows = rows;
        _picked = picked;
        _version++;
        InvalidateArrange();
    }

    public void ScrollToTop()
    {
        _bar.Value = 0;
    }

    /// <summary>A click on a row, or on its arrow.</summary>
    public void Press(WGCarriedRow row, bool arrow) => OnPressed?.Invoke(row, arrow);

    internal void Grab(WGCarriedItem item) => OnGrabbed?.Invoke(item);

    internal void LetGo(GUIBoundKeyEventArgs args) => OnLetGo?.Invoke(args);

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
        var total = _rows.Count * RowHeight;
        var scrolls = total > size.Y;
        if (_bar.Visible != scrolls)
            _bar.Visible = scrolls;

        _bar.MaxValue = MathF.Max(total, size.Y);
        _bar.Page = size.Y;
        _bar.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
        var width = scrolls ? size.X - _bar.DesiredSize.X : size.X;
        var scroll = scrolls ? _bar.Value : 0f;
        var shown = 0;
        for (var index = (int) (scroll / RowHeight); index < _rows.Count; index++)
        {
            var top = index * RowHeight - scroll;
            if (top >= size.Y)
                break;

            if (shown == _controls.Count)
            {
                var made = new WGCarriedRowControl(this, _looks);
                _controls.Add(made);
                AddChild(made);
            }

            var control = _controls[shown++];
            if (!control.Visible)
                control.Visible = true;

            if (control.Version != _version || control.Row != _rows[index])
            {
                control.Version = _version;
                control.Display(_rows[index], _rows[index].Item?.Uid is { } uid && uid == _picked);
            }

            var cell = new Vector2(width, RowHeight);
            control.Measure(cell);
            control.Arrange(UIBox2.FromDimensions(new Vector2(0, top), cell));
        }

        for (var i = shown; i < _controls.Count; i++)
        {
            if (_controls[i].Visible)
                _controls[i].Visible = false;
        }
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        // At its end the page goes on scrolling.
        if (!_bar.Visible)
            return;

        _bar.ValueTarget -= args.Delta.Y * ScrollStep;
        args.Handle();
    }
}

/// <summary>A row of the list. It gets another line of the data as the list scrolls.</summary>
public sealed class WGCarriedRowControl : ContainerButton, IWGCarriedTarget
{
    private const float Indent = 16;
    private const float Picture = 28;

    private readonly WGCarriedList _list;
    private readonly WGCarriedLooks _looks;
    private readonly Control _indent = new();
    private readonly WGPanelKey _arrow;
    private readonly LayeredTextureRect _picture = new()
    {
        SetSize = new Vector2(Picture, Picture),
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        CanShrink = true,
        VerticalAlignment = VAlignment.Center,
        MouseFilter = MouseFilterMode.Ignore,
    };
    private readonly WGPanelIcon _icon = new(null, WGPanelStyle.Muted, Picture);
    private readonly Label _title = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Text);
    private readonly Label _detail = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Small);
    private readonly WGPanelIcon _lock = new("lock", WGPanelStyle.Caution, WGPlayerPanelSizes.Flag, WGPlayerPanelSizes.SmallIcon);

    internal int Version;

    public WGCarriedRow? Row { get; private set; }

    public WGCarriedDrop? Drop => Row?.Drop;

    public WGCarriedRowControl(WGCarriedList list, WGCarriedLooks looks)
    {
        _list = list;
        _looks = looks;
        AddStyleClass(WGPanelStyle.Row);
        _arrow = new WGPanelKey("chevron-right", string.Empty, () =>
        {
            if (Row != null)
                _list.Press(Row, true);
        });
        var face = new WGPanelSqueezeRow { Separation = WGPlayerPanelSizes.IconGap, HorizontalExpand = true, Margin = new Thickness(0, 0, 6, 0) };
        foreach (var part in new Control[] { _indent, _arrow, _picture, _icon, _title, _lock, _detail })
        {
            face.AddChild(part);
        }

        // The way to a thing gives its room up first, and the tooltip has all of it.
        face.Fill(_title);
        face.Shrink(_detail, 0.3f);
        face.Shrink(_title);
        AddChild(face);
        OnPressed += _ =>
        {
            if (Row != null)
                _list.Press(Row, false);
        };
        WGPanelToolTip.Use(this, false);
    }

    public void Display(WGCarriedRow row, bool picked)
    {
        Row = row;
        _indent.SetWidth = row.Depth * Indent;
        // A line without an arrow keeps its place, so names of one level line up.
        _arrow.Modulate = row.Opens ? Color.White : Color.Transparent;
        _arrow.MouseFilter = row.Opens ? MouseFilterMode.Stop : MouseFilterMode.Ignore;
        _arrow.Icon.Set(row.IsOpen ? "chevron-down" : "chevron-right", WGPanelStyle.Muted);
        _arrow.ToolTip = row.Opens ? Loc.GetString(row.IsOpen ? "wg-player-panel-inventory-close" : "wg-player-panel-inventory-open") : null;
        _picture.Visible = row.Item != null;
        if (row.Item != null)
            _picture.Textures = _looks.PictureOf(row.Item.Prototype);

        _icon.Visible = row.Floor || row.More != null;
        _icon.Set(row.Floor ? "shoe-prints" : row.More != null ? "ellipsis" : null, WGPanelStyle.Muted);
        _title.Text = row.Title;
        WGPanelStyle.Recolor(_title, row.Item != null || row.Floor ? WGPanelStyle.Text : WGPanelStyle.Muted);
        _detail.Text = row.Detail;
        _lock.Visible = row.Item?.Held != null;
        Disabled = row is { Item: null, Floor: false, More: null };
        var words = row.Detail.Length > 0 ? string.Concat(row.Title, "\n", row.Detail) : row.Title;
        ToolTip = row.Item?.Held is { } held ? string.Concat(words, "\n", held) : words;
        WGPanelStyle.Toggle(this, WGPanelStyle.RowPicked, picked);
        SetAimed(false);
    }

    public void SetAimed(bool aimed) => WGPanelStyle.Toggle(this, WGPanelStyle.RowLit, aimed);

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function == EngineKeyFunctions.UIClick && Row?.Item is { } item)
            _list.Grab(item);
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            _list.LetGo(args);
    }
}
