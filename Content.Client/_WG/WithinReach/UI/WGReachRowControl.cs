using System.Numerics;
using Content.Shared._WG.WithinReach;
using Content.Shared.Input;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._WG.WithinReach.UI;

/// <summary>What a player did to a row.</summary>
public enum WGReachRowPress : byte
{
    /// <summary>A click on the row.</summary>
    Take,
    /// <summary>A click with Shift held, or the row's first button.</summary>
    Send,
    /// <summary>The button for all things of the row, on a tile the count in its corner.</summary>
    SendAll,
    Menu,
    Examine,
    Activate,
    AltActivate,
}

/// <summary>
/// A row or a tile. The list has only as many as are in view, and gives them other rows of the data as it scrolls.
/// </summary>
public sealed partial class WGReachRowControl : ContainerButton
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IInputManager _input = default!;

    public const string StyleClassRow = "WGReachRow";
    public const string StyleClassTile = "WGReachTile";
    public const string StyleClassName = "WGReachName";
    public const string StyleClassSmall = "WGReachSmall";
    public const string StyleClassCount = "WGReachCount";

    private readonly WGReachList _list;
    private readonly SpriteView _icon;
    private readonly WGReachCaption _name;
    private readonly Label _count;
    private readonly Button? _one;
    private readonly Button _all;
    private WGReachRow? _pressed;

    public WGReachRow? Row { get; private set; }

    /// <summary>Which state of the list this control shows.</summary>
    internal int Version;

    public WGReachRowControl(WGReachList list, bool tile)
    {
        IoCManager.InjectDependencies(this);
        _list = list;
        MuteSounds = true;
        RectClipContent = true;
        AddStyleClass(tile ? StyleClassTile : StyleClassRow);

        _icon = new SpriteView(_entities)
        {
            SetSize = new Vector2(tile ? 32 : 28),
            OverrideDirection = Direction.South,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };
        _name = new WGReachCaption(tile ? StyleClassSmall : StyleClassName, tile) { HorizontalExpand = true };
        _count = new Label { StyleClasses = { StyleClassCount } };

        if (tile)
        {
            _count.HorizontalAlignment = HAlignment.Right;
            _count.VerticalAlignment = VAlignment.Top;

            // The count in the corner is the button for all of them, big enough to hit.
            _all = MakeButton(WGReachRowPress.SendAll);
            _all.HorizontalAlignment = HAlignment.Right;
            _all.VerticalAlignment = VAlignment.Top;
            _all.MinSize = new Vector2(30, 22);
            AddChild(new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Vertical,
                Margin = new Thickness(2),
                Children = { _icon, _name },
            });
            AddChild(_count);
            AddChild(_all);
            return;
        }

        _one = MakeButton(WGReachRowPress.Send);
        _all = MakeButton(WGReachRowPress.SendAll);
        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            Margin = new Thickness(4, 0),
            Children = { _icon, _name, _count, _one, _all },
        });
    }

    private Button MakeButton(WGReachRowPress press)
    {
        var button = new Button { VerticalAlignment = VAlignment.Center, StyleClasses = { WGReachIconButton.StyleClassKey } };
        button.OnPressed += _ =>
        {
            if (Row is { Gone: false } row)
                _list.Press(row, press);
        };
        return button;
    }

    /// <summary>Shows a row of the data.</summary>
    /// <param name="send">What the button for one thing says, or null if there is nowhere to send it.</param>
    public void Display(WGReachRow row, string? send)
    {
        Row = row;
        if (_icon.Entity?.Owner != row.Shown)
            _icon.SetEntity(_entities.EntityExists(row.Shown) ? row.Shown : (EntityUid?) null);

        _name.Text = row.Key.Name;
        var several = row.Items.Count > 1;
        var count = several ? Loc.GetString("wg-within-reach-row-count", ("count", row.Items.Count)) : string.Empty;
        SetText(_count, row.Gone ? Loc.GetString("wg-within-reach-row-gone") : _one == null ? string.Empty : count);
        ToolTip = row.Key.Name;
        Modulate = row.Gone ? Color.White.WithAlpha(0.45f) : Color.White;

        // A row can have more things than one run takes, and then its button says so.
        const int most = WGReachRequestEvent.MaxItems;
        var all = row.Items.Count > most ? Loc.GetString("wg-within-reach-row-part", ("count", most))
            : _one == null ? count
            : Loc.GetString("wg-within-reach-row-all");
        if (_all.Text != all)
            _all.Text = all;
        _all.ToolTip = row.Items.Count > most
            ? Loc.GetString("wg-within-reach-row-part-tooltip", ("part", most), ("count", row.Items.Count))
            : Loc.GetString("wg-within-reach-row-all-tooltip", ("count", row.Items.Count));

        if (_one == null)
        {
            _all.Visible = several;
            _all.Disabled = send == null;

            // From a hundred on the count needs so much room that the picture makes way for it. It takes up
            // the same height, so that the names of all tiles line up.
            var wide = several && all.Length > 3;
            _icon.HorizontalAlignment = wide ? HAlignment.Left : HAlignment.Center;
            _icon.SetSize = new Vector2(wide ? 28 : 32);
            _icon.Margin = new Thickness(0, wide ? 2 : 0);
            return;
        }

        if (send != null && _one.Text != send)
            _one.Text = send;
        _one.Visible = send != null && !row.Gone;
        _all.Visible = send != null && several;
    }

    /// <summary>Sets a text only if it is another, as a label is laid out again each time.</summary>
    private static void SetText(Label label, string text)
    {
        if (label.Text != text)
            label.Text = text;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (Row is not { Gone: false } row)
            return;

        if (args.Function == EngineKeyFunctions.UIClick)
        {
            _pressed = row;
            _list.StartDrag(row);
            args.Handle();
            return;
        }

        // Shift with a click selects text or examines, whichever is bound first, and never comes as a plain click.
        var shift = _input.IsKeyDown(Keyboard.Key.Shift);
        WGReachRowPress press;
        if (args.Function == EngineKeyFunctions.TextCursorSelect || args.Function == ContentKeyFunctions.ExamineEntity && shift)
            press = WGReachRowPress.Send;
        else if (args.Function == ContentKeyFunctions.ExamineEntity)
            press = WGReachRowPress.Examine;
        else if (args.Function == EngineKeyFunctions.UseSecondary)
            press = WGReachRowPress.Menu;
        else if (args.Function == ContentKeyFunctions.ActivateItemInWorld)
            press = WGReachRowPress.Activate;
        else if (args.Function == ContentKeyFunctions.AltActivateItemInWorld)
            press = WGReachRowPress.AltActivate;
        else
            return;

        _list.Press(row, press);
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function != EngineKeyFunctions.UIClick || _pressed is not { } row)
            return;

        _pressed = null;
        // The wheel can bring another row here while the button is held; then nothing is taken.
        if (!_list.EndDrag(row, args.PointerLocation) && HasPoint(args.RelativePosition) && Row == row && !row.Gone)
            _list.Press(row, WGReachRowPress.Take);
        args.Handle();
    }
}
