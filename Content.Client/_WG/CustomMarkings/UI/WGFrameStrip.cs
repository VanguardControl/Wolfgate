using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.CustomMarkings.UI;

/// <summary>A row of tiles, one for each frame of an animation: clicking one picks it, and dragging it along the row moves it there.</summary>
public abstract class WGFrameStrip : BoxContainer
{
    /// <summary>The tiles, from the left. The strip takes their clicks, so a frame can be dragged from anywhere on it.</summary>
    protected readonly List<Control> Tiles = new();

    /// <summary>How many tiles at the start are no frames, and stay where they are.</summary>
    protected virtual int Before => 0;

    /// <summary>The tile to scroll to once the strip is laid out.</summary>
    private int? _reveal;

    private int _shown = -1;
    private ScrollContainer? _scroll;

    /// <summary>The frame being dragged, where it is now.</summary>
    private int? _dragging;

    private bool _moved;

    /// <summary>A frame was clicked; less than 0 for a tile before the first.</summary>
    public event Action<int>? FramePicked;

    /// <summary>A frame was first dragged off its place.</summary>
    public event Action? DragStarted;

    /// <summary>The dragged frame goes from one place to another.</summary>
    public event Action<int, int>? FrameMoved;

    /// <summary>A frame that was moved was let go.</summary>
    public event Action? DragEnded;

    protected WGFrameStrip()
    {
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 4;
        MouseFilter = MouseFilterMode.Stop;
    }

    /// <summary>Has what the strip scrolls in show a tile, once another one is picked.</summary>
    protected void Reveal(int tile)
    {
        if (tile == _shown)
            return;

        _shown = tile;
        _reveal = tile;
    }

    /// <summary>What the strip scrolls in may have less room now.</summary>
    private void RevealAgain()
    {
        _reveal = _shown;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _scroll = Scroll();
        if (_scroll != null)
            _scroll.OnResized += RevealAgain;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_scroll != null)
            _scroll.OnResized -= RevealAgain;

        _scroll = null;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_reveal is not { } tile || !VisibleInTree || !IsArrangeValid)
            return;

        _reveal = null;
        if (tile < 0 || tile >= Tiles.Count || _scroll is not { } scroll)
            return;

        var left = Tiles[tile].Position.X;
        var right = left + Tiles[tile].Width;
        if (left < scroll.HScroll)
            scroll.HScrollTarget = scroll.HScroll = left;
        else if (right > scroll.HScroll + scroll.Width)
            scroll.HScrollTarget = scroll.HScroll = right - scroll.Width;
    }

    private ScrollContainer? Scroll()
    {
        for (var at = Parent; at != null; at = at.Parent)
        {
            if (at is ScrollContainer scroll)
                return scroll;
        }

        return null;
    }

    /// <summary>Which frame's tile is at a point along the strip, or the nearest end when the point is past one.</summary>
    private int? FrameAt(float x, bool nearest)
    {
        if (Tiles.Count == 0)
            return null;

        if (x < 0)
            return nearest ? -Before : null;

        for (var i = 0; i < Tiles.Count; i++)
        {
            if (x < Tiles[i].Position.X + Tiles[i].Size.X + (SeparationOverride ?? 0) / 2f)
                return i - Before;
        }

        return nearest ? Tiles.Count - 1 - Before : null;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function != EngineKeyFunctions.UIClick || FrameAt(args.RelativePosition.X, false) is not { } frame)
            return;

        Press(frame);
        args.Handle();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        if (_dragging != null && FrameAt(args.RelativePosition.X, true) is { } to)
            DragTo(to);
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (args.Function == EngineKeyFunctions.UIClick)
            LetGo();
    }

    /// <summary>The button went down on a frame.</summary>
    public void Press(int frame)
    {
        _dragging = frame >= 0 ? frame : null;
        _moved = false;
        FramePicked?.Invoke(frame);
    }

    /// <summary>The cursor is over a frame's place with the button still down.</summary>
    public void DragTo(int to)
    {
        to = Math.Max(0, to);
        if (_dragging is not { } from || to == from)
            return;

        if (!_moved)
        {
            _moved = true;
            DragStarted?.Invoke();
        }

        FrameMoved?.Invoke(from, to);
        _dragging = to;
    }

    public void LetGo()
    {
        if (_dragging == null)
            return;

        _dragging = null;
        if (_moved)
            DragEnded?.Invoke();
    }
}
