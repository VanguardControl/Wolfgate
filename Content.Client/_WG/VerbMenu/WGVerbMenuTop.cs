using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Client._WG.FontAwesome;
using Content.Client._Onyx.Medical.HealthAnalyzer;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.Client._WG.VerbMenu;

/// <summary>
/// What stands above the list of the right-click menu: who or what was clicked, the quick row and the search. One is made
/// and moved into whichever menu is open.
/// </summary>
public sealed class WGVerbMenuTop : BoxContainer
{
    public const string StyleClassGlyph = "WGVerbMenuGlyph";
    public const string StyleClassSmall = "WGVerbMenuSmall";
    public const string StyleClassName = "WGVerbMenuName";
    public const string StyleClassTop = "WGVerbMenuTop";

    /// <summary>Room for the hint and the buttons that take the header's place while a quick button is changed.</summary>
    private const float HeaderHeight = 52;

    private readonly PanelContainer _headerPanel;
    private readonly BoxContainer _header;
    private readonly BoxContainer _edit;
    private readonly WGVerbQuickRow _quickRow;
    private readonly BodyRigSpriteView _picture;
    private readonly EllipsisLabel _name;
    private readonly EllipsisLabel _detail;
    private readonly EllipsisLabel _staff;
    private readonly List<Control> _buttons = new();
    private Tooltip? _tip;
    private int? _keyed;
    private bool _showsHeader = true;

    public readonly WGVerbQuickButton[] Quick = new WGVerbQuickButton[WGVerbMenuSystem.MaxQuick];
    public readonly LineEdit Search;

    /// <summary>A key on a quick button.</summary>
    public event Action<WGVerbQuickButton, GUIBoundKeyEventArgs>? OnQuickKey;

    /// <summary>Moves the button being changed to the left (-1) or right (1).</summary>
    public event Action<int>? OnMove;

    /// <summary>Puts the quick row of this kind of target back as it came.</summary>
    public event Action? OnReset;

    /// <summary>Stops changing the quick row.</summary>
    public event Action? OnDone;

    /// <summary>Opens the window for the quick rows.</summary>
    public event Action? OnCustomize;

    /// <summary>The gear in the header.</summary>
    public readonly ContainerButton Gear;

    public WGVerbMenuTop()
    {
        Orientation = LayoutOrientation.Vertical;
        MouseFilter = MouseFilterMode.Stop; // or a click on the header reaches what is behind the menu

        _picture = new BodyRigSpriteView
        {
            SetSize = new Vector2(40, 40),
            OverrideDirection = Direction.South,
            Stretch = SpriteView.StretchMode.Fit,
        };
        _name = new EllipsisLabel { StyleClasses = { StyleClassName } };
        _detail = new EllipsisLabel { StyleClasses = { StyleClassSmall } };
        _staff = new EllipsisLabel { StyleClasses = { StyleClassSmall }, Visible = false };
        Gear = MakeButton("gear", "wg-verb-menu-customize", () => OnCustomize?.Invoke());
        Gear.SetSize = new Vector2(26, 26);
        Gear.VerticalAlignment = VAlignment.Top;
        Gear.Margin = new Thickness(0, 3, 3, 0);
        _header = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            MinHeight = HeaderHeight,
            Children =
            {
                _picture,
                new BoxContainer
                {
                    Orientation = LayoutOrientation.Vertical,
                    HorizontalExpand = true,
                    VerticalAlignment = VAlignment.Center,
                    Margin = new Thickness(6, 0, 4, 0),
                    Children = { _name, _detail, _staff },
                },
                Gear,
            },
        };

        // The same height as the header it stands in for, so the list below doesn't move.
        _edit = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            Align = AlignMode.Center,
            MinHeight = HeaderHeight,
            Visible = false,
            Children =
            {
                new Label
                {
                    Text = Loc.GetString("wg-verb-menu-edit-hint"),
                    ClipText = true,
                    Margin = new Thickness(8, 0, 4, 0),
                    StyleClasses = { StyleClassSmall },
                },
                new BoxContainer
                {
                    Orientation = LayoutOrientation.Horizontal,
                    Margin = new Thickness(4, 0),
                    Children =
                    {
                        MakeCustomize(),
                        MakeButton("arrow-left", "wg-verb-menu-edit-left", () => OnMove?.Invoke(-1)),
                        MakeButton("arrow-right", "wg-verb-menu-edit-right", () => OnMove?.Invoke(1)),
                        MakeButton("rotate-left", "wg-verb-menu-edit-reset", () => OnReset?.Invoke()),
                        MakeButton("xmark", "wg-verb-menu-edit-done", () => OnDone?.Invoke()),
                    },
                },
            },
        };
        _headerPanel = new PanelContainer { StyleClasses = { StyleClassTop }, Children = { _header, _edit } };
        AddChild(_headerPanel);

        _quickRow = new WGVerbQuickRow { Margin = new Thickness(1, 2) };
        for (var i = 0; i < Quick.Length; i++)
        {
            var button = new WGVerbQuickButton(i);
            button.OnKeyBindDown += args => OnQuickKey?.Invoke(button, args);
            Quick[i] = button;
            _quickRow.AddChild(button);
        }

        AddChild(_quickRow);

        Search = MakeSearch();
        AddChild(Search);
    }

    /// <summary>A search field as the menus have it.</summary>
    public static LineEdit MakeSearch()
    {
        return new LineEdit { PlaceHolder = Loc.GetString("wg-verb-menu-search"), Margin = new Thickness(2, 2, 2, 3) };
    }

    /// <summary>Everything here that the pointer can be on, this included.</summary>
    public IEnumerable<Control> PointerControls()
    {
        yield return this;
        yield return Search;
        yield return _name;
        yield return _detail;
        yield return _staff;
        foreach (var button in Quick)
        {
            yield return button;
        }

        foreach (var button in _buttons)
        {
            yield return button;
        }
    }

    /// <summary>Shows the parts the player wants.</summary>
    public void SetParts(WGVerbMenuParts parts)
    {
        _showsHeader = parts.Header;
        _headerPanel.Visible = parts.Header;
        _quickRow.Visible = parts.Quick;
        Gear.Visible = parts.Quick;
        Search.Visible = parts.Search;

        // Without a header, what a right-click on a quick button brings up goes below it, so the button stays put.
        _headerPanel.SetPositionInParent(parts.Header ? 0 : 1);
    }

    /// <summary>Shows who or what the menu is for.</summary>
    /// <param name="staff">A line of its own that only staff get. The header is higher with it, from the start.</param>
    public void SetTarget(EntityUid? uid, string name, string detail, string? staff = null)
    {
        _picture.SetEntity(uid);
        SetLine(_name, name);
        SetLine(_detail, detail);
        SetLine(_staff, staff ?? string.Empty);
        _staff.Visible = staff != null;
    }

    private static void SetLine(EllipsisLabel label, string text)
    {
        label.Text = text;
        label.ToolTip = text;
    }

    /// <summary>Unbinds the quick buttons, for another target or another choice of actions.</summary>
    public void ForgetVerbs()
    {
        foreach (var button in Quick)
        {
            button.Verb = null;
            button.Asking = false;
        }
    }

    /// <summary>Marks the button being changed, and shows what can be done with it. Null when none is.</summary>
    public void SetEditing(int? slot)
    {
        if (!_showsHeader)
            _edit.SetHeight = float.NaN;
        else if (slot != null && _header.Visible && _header.Height > 0)
            _edit.SetHeight = _header.Height;

        _headerPanel.Visible = _showsHeader || slot != null;
        _edit.Visible = slot != null;
        _header.Visible = slot == null;
        foreach (var button in Quick)
        {
            button.SetPicked(button.Slot == slot);
        }
    }

    /// <summary>Marks the quick button the arrow keys are on, and shows its tooltip. Null when none is.</summary>
    public void SetKeyed(int? slot)
    {
        _keyed = slot;
        foreach (var button in Quick)
        {
            button.SetKeyed(button.Slot == slot);
        }

        RefreshTip();
    }

    /// <summary>Puts the tooltip of the button the arrow keys are on under it. The engine only shows those of the pointer.</summary>
    public void RefreshTip()
    {
        DropTip();
        if (_keyed is not { } slot || Quick[slot].ToolTip is not { Length: > 0 } text || Root is not { } root)
            return;

        _tip = new Tooltip { Text = text };
        root.PopupRoot.AddChild(_tip);
        _tip.Measure(root.Size);
        var under = Quick[slot].GlobalPosition + new Vector2(0, Quick[slot].Height + 4 + _tip.DesiredSize.Y);
        Tooltips.PositionTooltip(root.Size, under, _tip);
    }

    /// <summary>Takes the tooltip away with the menu, which can be hidden while its contents stay.</summary>
    private void DropTip()
    {
        _tip?.Orphan();
        _tip = null;
    }

    protected override void VisibilityChanged(bool newVisible)
    {
        base.VisibilityChanged(newVisible);
        if (!newVisible)
            DropTip();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        DropTip();
    }

    /// <summary>The tooltip shown for the arrow keys, for tests.</summary>
    public string? KeyedTip => _tip?.Text;

    /// <summary>The line that opens the window, among what a right-click on a quick button brings up.</summary>
    private ContainerButton MakeCustomize()
    {
        var gear = WGFontAwesome.Label("gear", 10);
        gear.AddStyleClass(StyleClassGlyph);
        gear.VerticalAlignment = VAlignment.Center;
        var button = new ContainerButton
        {
            SetHeight = 28,
            HorizontalExpand = true,
            Margin = new Thickness(1, 0),
            Children =
            {
                new BoxContainer
                {
                    Orientation = LayoutOrientation.Horizontal,
                    SeparationOverride = 6,
                    Margin = new Thickness(4, 0),
                    Children =
                    {
                        gear,
                        new Label
                        {
                            Text = Loc.GetString("wg-verb-menu-customize-short"),
                            HorizontalExpand = true,
                            ClipText = true,
                            VerticalAlignment = VAlignment.Center,
                            StyleClasses = { StyleClassSmall },
                        },
                    },
                },
            },
            ToolTip = Loc.GetString("wg-verb-menu-customize"),
        };
        button.SetOnlyStyleClass(WGVerbQuickButton.StyleClassQuick);
        button.OnPressed += _ => OnCustomize?.Invoke();
        _buttons.Add(button);
        return button;
    }

    private ContainerButton MakeButton(string icon, string tooltip, Action pressed)
    {
        var button = IconButton(icon, tooltip, pressed);
        _buttons.Add(button);
        return button;
    }

    /// <summary>A small button with an icon and a tooltip.</summary>
    public static ContainerButton IconButton(string icon, string tooltip, Action pressed)
    {
        var button = new ContainerButton
        {
            SetSize = new Vector2(28, 28),
            Margin = new Thickness(1, 0),
            VerticalAlignment = VAlignment.Center,
            ToolTip = Loc.GetString(tooltip),
        };
        button.SetOnlyStyleClass(WGVerbQuickButton.StyleClassQuick);

        var glyph = WGFontAwesome.Label(icon, 12);
        glyph.AddStyleClass(StyleClassGlyph);
        glyph.HorizontalAlignment = HAlignment.Center;
        glyph.VerticalAlignment = VAlignment.Center;
        button.AddChild(glyph);
        button.OnPressed += _ => pressed();
        return button;
    }
}
