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

    /// <summary>The list on show.</summary>
    public GridContainer ActiveBody => ShowsResults ? Results : MenuBody;

    /// <summary>Makes the whole panel count as the menu for the pointer, headings and edges included.</summary>
    private void WgKeepOpen()
    {
        MenuPanel.MouseFilter = MouseFilterMode.Stop;
        _uiController.WgKeepOpenFrom(MenuPanel);
        _uiController.WgKeepOpenFrom(Scroll);
    }

    /// <summary>Gives the menu a set width, so a longer row doesn't widen it, or with null the width of its rows.</summary>
    public void SetFixedWidth(float? width)
    {
        MenuPanel.SetWidth = width ?? float.NaN;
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
        Scroll.MaxHeight = _listHeight;
        base.Open(box, altPos, altPosUp);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        // Frames are updated before they are laid out, so the first one still has the place of the last time.
        if (!Visible || _pinned || ++_framesOpen < 2 || Height <= 0 || !IsArrangeValid || Parent is not PopupContainer container)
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
