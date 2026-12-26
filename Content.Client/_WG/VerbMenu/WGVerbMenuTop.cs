using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Client._WG.FontAwesome;
using Content.Client._Onyx.Medical.HealthAnalyzer;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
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
    public const int QuickCount = 4;

    private const float HeaderHeight = 44;
    private const float StaffHeaderHeight = 60;

    private readonly PanelContainer _headerPanel;
    private readonly BoxContainer _header;
    private readonly BoxContainer _edit;
    private readonly WGVerbQuickRow _quickRow;
    private readonly BodyRigSpriteView _picture;
    private readonly EllipsisLabel _name;
    private readonly EllipsisLabel _detail;
    private readonly EllipsisLabel _staff;

    public readonly WGVerbQuickButton[] Quick = new WGVerbQuickButton[QuickCount];
    public readonly LineEdit Search;

    /// <summary>A key on a quick button.</summary>
    public event Action<WGVerbQuickButton, GUIBoundKeyEventArgs>? OnQuickKey;

    /// <summary>Moves the button being changed to the left (-1) or right (1).</summary>
    public event Action<int>? OnMove;

    /// <summary>Puts the quick row of this kind of target back as it came.</summary>
    public event Action? OnReset;

    /// <summary>Stops changing the quick row.</summary>
    public event Action? OnDone;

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
        _header = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SetHeight = HeaderHeight,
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
            },
        };

        // The same height as the header it stands in for, so the list below doesn't move.
        _edit = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SetHeight = HeaderHeight,
            Visible = false,
            Children =
            {
                new Label
                {
                    Text = Loc.GetString("wg-verb-menu-edit-hint"),
                    HorizontalExpand = true,
                    ClipText = true,
                    Margin = new Thickness(8, 0, 4, 0),
                    StyleClasses = { StyleClassSmall },
                },
                EditButton("arrow-left", "wg-verb-menu-edit-left", () => OnMove?.Invoke(-1)),
                EditButton("arrow-right", "wg-verb-menu-edit-right", () => OnMove?.Invoke(1)),
                EditButton("rotate-left", "wg-verb-menu-edit-reset", () => OnReset?.Invoke()),
                EditButton("xmark", "wg-verb-menu-edit-done", () => OnDone?.Invoke()),
            },
        };
        _headerPanel = new PanelContainer { StyleClasses = { StyleClassTop }, Children = { _header, _edit } };
        AddChild(_headerPanel);

        _quickRow = new WGVerbQuickRow { Margin = new Thickness(1, 2) };
        for (var i = 0; i < QuickCount; i++)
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

        foreach (var control in _edit.Children)
        {
            if (control is ContainerButton)
                yield return control;
        }
    }

    /// <summary>Shows the header and quick row, or only the search.</summary>
    public void SetCompact(bool compact)
    {
        _headerPanel.Visible = !compact;
        _quickRow.Visible = !compact;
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

        var height = staff == null ? HeaderHeight : StaffHeaderHeight;
        _header.SetHeight = height;
        _edit.SetHeight = height;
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

        _quickRow.Forget();
    }

    /// <summary>Marks the button being changed, and shows what can be done with it. Null when none is.</summary>
    public void SetEditing(int? slot)
    {
        _edit.Visible = slot != null;
        _header.Visible = slot == null;
        foreach (var button in Quick)
        {
            button.SetPicked(button.Slot == slot);
        }
    }

    private static ContainerButton EditButton(string icon, string tooltip, Action pressed)
    {
        var button = new ContainerButton
        {
            SetSize = new Vector2(30, 30),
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
