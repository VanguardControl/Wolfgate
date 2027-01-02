using System.Linq;
using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.ContextMenu.UI;

// What the verb menu adds to a context menu: room above the list, a second list for search results, and a place that
// it keeps while rows are added.
public sealed partial class ContextMenuPopup
{
    private float _listHeight;
    private bool _pinned;
    private int _framesOpen;
    private GridContainer? _results;
    private MouseFilterMode _classicFilter;

    /// <summary>How high the list gets before it scrolls.</summary>
    public float ListHeight
    {
        get => _listHeight;
        set
        {
            _listHeight = value;
            Scroll.MaxHeight = value;
        }
    }

    /// <summary>Room above the list that doesn't scroll.</summary>
    public BoxContainer Top => TopBox;

    /// <summary>What a search found. Shown in place of the list by <see cref="ShowsResults"/>.</summary>
    public GridContainer Results
    {
        get
        {
            if (_results != null)
                return _results;

            _results = new GridContainer { VSeparationOverride = 0, HSeparationOverride = 0, Visible = false };
            Scroll.AddChild(_results);
            return _results;
        }
    }

    public bool ShowsResults
    {
        get => _results is { Visible: true };
        set
        {
            if (value == ShowsResults)
                return;

            Results.Visible = value;
            MenuBody.Visible = !value;
            Scroll.VScroll = 0;
        }
    }

    /// <summary>What the list scrolls in, for tests.</summary>
    public ScrollContainer ListArea => Scroll;

    /// <summary>The list on show.</summary>
    public GridContainer ActiveBody => ShowsResults ? Results : MenuBody;

    /// <summary>
    /// Makes the whole panel count as the menu for the pointer, headings and edges included. The panel only takes the pointer
    /// in the new menu, which is settled when it opens.
    /// </summary>
    private void WgKeepOpen()
    {
        _classicFilter = MenuPanel.MouseFilter;
        _uiController.WgKeepOpenFrom(MenuPanel);
        _uiController.WgKeepOpenFrom(Scroll);
    }

    /// <summary>Gives the menu a set width, so a longer row doesn't widen it, or with null the width of its rows.</summary>
    public void SetFixedWidth(float? width)
    {
        MenuPanel.SetWidth = width ?? float.NaN;
    }

    /// <summary>Where each row of the list starts, from the top of the list, in virtual pixels.</summary>
    public Dictionary<Control, float> RowOffsets()
    {
        var offsets = new Dictionary<Control, float>();
        var at = 0f;
        foreach (var row in MenuBody.Children)
        {
            offsets[row] = at;
            at += RowHeight(row);
        }

        return offsets;
    }

    private float RowHeight(Control row)
    {
        if (!row.IsMeasureValid)
            row.Measure(new Vector2(MenuBody.Width > 0 ? MenuBody.Width : float.PositiveInfinity, float.PositiveInfinity));

        return row.Visible ? row.DesiredPixelSize.Y / UIScale : 0;
    }

    /// <summary>
    /// The row somebody is at: under the pointer, with its submenu open, or picked with the keyboard. None while the pointer
    /// is on another part of this menu, which has to stay where it is as well.
    /// </summary>
    public Control? RowInUse()
    {
        for (var control = UserInterfaceManager.CurrentlyHovered; control != null; control = control.Parent)
        {
            if (control.Parent == MenuBody)
                return control;
            if (control == this)
                return null;
        }

        return MenuBody.Children.FirstOrDefault(row => row is ContextMenuElement { MadeSubMenu.Visible: true })
            ?? MenuBody.Children.FirstOrDefault(row => row is ContextMenuElement { KeySelected: true });
    }

    /// <summary>
    /// Keeps a row where it is on the screen after others were added above it: the list scrolls, or the menu moves up
    /// as far as there is space.
    /// </summary>
    /// <returns>How far the list was moved up for it.</returns>
    public float HoldRow(Control? row, Dictionary<Control, float> before, Dictionary<Control, float> after)
    {
        if (!_pinned || !Visible || ShowsResults || Parent is not PopupContainer container || row == null
            || !before.TryGetValue(row, out var was) || !after.TryGetValue(row, out var now) || MathF.Abs(now - was) < 0.5f)
            return 0;

        var top = Position.Y;
        var scroll = Scroll.GetScrollValue().Y;
        var chrome = Height - Scroll.Height;
        var content = MenuBody.Children.Sum(RowHeight);
        var wanted = scroll + now - was;

        // Scrolling moves nothing but the list, so that goes first.
        var view = MathF.Min(content, MathF.Min(_listHeight, container.Height - top - chrome));
        var newTop = top;
        var newScroll = wanted;
        if (wanted < 0 || wanted > content - view)
        {
            view = MathF.Min(content, MathF.Min(_listHeight, container.Height - chrome));
            newScroll = Math.Clamp(wanted, 0, MathF.Max(0, content - view));
            newTop = Math.Clamp(top - scroll - (now - was) + newScroll, 0, MathF.Max(0, container.Height - chrome - view));
        }

        // The list only takes a scroll position it has the length for, so it is laid out first, with all that is around it.
        Scroll.MaxHeight = MathF.Min(_listHeight, container.Height - newTop - chrome);
        PopupContainer.SetPopupOrigin(this, new Vector2(Position.X, newTop));
        for (Control? control = MenuBody; control != null && control != container; control = control.Parent)
        {
            control.InvalidateMeasure();
        }

        Measure(container.Size);
        Arrange(UIBox2.FromDimensions(new Vector2(Position.X, newTop), DesiredSize));
        Scroll.VScroll = newScroll;
        return top - scroll - (newTop - newScroll);
    }

    /// <summary>
    /// Lets a menu that was laid out near the bottom of the screen with few rows find a new place, so late ones don't stay out
    /// of sight below its edge. Not while the pointer is on it, unless there isn't even one row to see.
    /// </summary>
    public void WgFindPlace()
    {
        if (!_pinned || !Visible || ShowsResults || Parent is not PopupContainer container || Scroll.MaxHeight > _listHeight - 0.5f
            || MenuBody.Children.Sum(RowHeight) <= Scroll.MaxHeight + 0.5f
            || Scroll.Height >= ContextMenuElement.ElementHeight && PointerIsHere())
            return;

        // The container moves it up as it does when a menu opens, and the next frames settle it again.
        _pinned = false;
        _framesOpen = 0;
        Scroll.MaxHeight = _listHeight;
        for (Control? control = MenuBody; control != null && control != container; control = control.Parent)
        {
            control.InvalidateMeasure();
        }
    }

    private bool PointerIsHere()
    {
        for (var control = UserInterfaceManager.CurrentlyHovered; control != null; control = control.Parent)
        {
            if (control == this)
                return true;
        }

        return false;
    }

    /// <summary>Scrolls as far as needed to show a row.</summary>
    public void ScrollTo(Control row)
    {
        var view = Scroll.Height;
        if (view <= 0)
            return;

        if (row.Position.Y < Scroll.VScrollTarget)
            Scroll.VScrollTarget = row.Position.Y;
        else if (row.Position.Y + row.Height > Scroll.VScrollTarget + view)
            Scroll.VScrollTarget = row.Position.Y + row.Height - view;
    }

    public override void Open(UIBox2? box = null, Vector2? altPos = null, Vector2? altPosUp = null)
    {
        _pinned = false;
        _framesOpen = 0;
        MenuPanel.MouseFilter = _uiController.WgClassic ? _classicFilter : MouseFilterMode.Stop;
        Scroll.MaxHeight = _listHeight;
        base.Open(box, altPos, altPosUp);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        // Frames are updated before they are laid out, so the first one still has the place of the last time.
        if (_uiController.WgClassic || !Visible || _pinned || ++_framesOpen < 2 || Height <= 0 || !IsArrangeValid || Parent is not PopupContainer container)
            return;

        // The container moves a menu that grows past the edge of the screen. From here on it scrolls instead, so nothing
        // moves under the pointer.
        _pinned = true;
        PopupContainer.SetPopupOrigin(this, Position);
        PopupContainer.SetAltOrigin(this, null);
        var room = container.Height - Position.Y - (Height - Scroll.Height);
        Scroll.MaxHeight = Math.Max(Scroll.Height, Math.Min(_listHeight, room));
    }
}
