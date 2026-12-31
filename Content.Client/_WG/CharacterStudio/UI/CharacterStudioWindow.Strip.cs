using Content.Client._WG.CustomMarkings.UI;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

// The strip along the bottom in Animate, under the layers and the canvas: the four dolls, and the frames of the animation worked
// on or those of the marking picked, with all that is done to frames.
public sealed partial class CharacterStudioWindow
{
    /// <summary>The strip, and the dolls' places in it and under the canvas.</summary>
    private Control _strip = default!;

    private Control _stripDolls = default!;
    private Control _dolls4 = default!;
    private BoxContainer _dollRow = default!;

    private StudioFrameStrip _poseRow = default!;

    /// <summary>The frames of a body, for a body that may have some.</summary>
    private Control _poseStrip = default!;

    /// <summary>The number that a frame being dragged is moved under, so that it is one step.</summary>
    private int _moveRun;

    /// <summary>What the pictures were last made from.</summary>
    private (BodyRigData? Body, int Facing, (BodyRigTrigger, int) Motion, Color Skin, Color Eyes, int Hidden) _pictured;

    /// <summary>The square of the canvas that the pictures show.</summary>
    private UIBox2i _pictureBox;

    /// <summary>Whether there are frames to show along the bottom.</summary>
    private bool ShowsStrip => _room == StudioRoom.Animate && (HasFrames || PickedMarking?.Art is { } art && (MaxFrames > 1 || art.Frames > 1));

    private Control BuildStrip()
    {
        _stripDolls = Row();
        var frames = Column(_poseStrip, Mark("marking-frames", _frames));
        frames.HorizontalExpand = true;
        _strip = Card(Row(_stripDolls, frames));
        _strip.Visible = false;
        return _strip;
    }

    /// <summary>Makes the row of a body's frames and the buttons under it.</summary>
    private void BuildPoseStrip()
    {
        _poseRow = new StudioFrameStrip(DrawPose) { ToolTip = Loc.GetString("wg-studio-strip-tooltip") };
        _poseRow.FramePicked += PickPose;
        _poseRow.DragStarted += () => _moveRun = _doc.NewRun();
        _poseRow.FrameMoved += MovePose;
        var strip = Column(
            FrameScroll(Mark("frames", _poseRow)),
            Mark("make-frames", _makeMotion),
            _poseControls);
        // The smallest window has no height to spare.
        strip.SeparationOverride = 0;
        _poseStrip = strip;
    }

    /// <summary>Has a row of frames scroll sideways once there are more than fit.</summary>
    private static ScrollContainer FrameScroll(Control row)
    {
        return new ScrollContainer { VScrollEnabled = false, HScrollEnabled = true, ReserveScrollbarSpace = true, HorizontalExpand = true, MinHeight = FrameStripHeight, Children = { row } };
    }

    /// <summary>Moves a frame of the animation worked on to another's place, together with the moves of the same drag as one step.</summary>
    private void MovePose(int from, int to)
    {
        if (MotionFrames is not { } frames || from == to || from < 0 || to < 0 || from >= frames.Count || to >= frames.Count)
            return;

        _doc.EditBody(body =>
        {
            var moved = FramesOf(body)!;
            var frame = moved[from];
            moved.RemoveAt(from);
            moved.Insert(to, frame);
        }, _moveRun);
        _pose = to;
        AfterEdit();
    }

    /// <summary>Puts the dolls in the strip while that is shown, and under the canvas otherwise.</summary>
    private void PlaceStrip()
    {
        var shown = ShowsStrip;
        if (_strip.Visible != shown || _dolls4.Parent == null)
        {
            _strip.Visible = shown;
            _dolls4.Orphan();
            (shown ? _stripDolls : _dollRow).AddChild(_dolls4);
            if (!shown)
            {
                _dolls4.SetPositionFirst();
                _poseRow.Forget();
            }
        }

        _dollRow.Visible = !shown;
        _panelHint.Visible = shown;
        _hintOver.Visible = !shown && Size.X < HintBeside;
        _poseStrip.Visible = shown && PickedMarking == null;
    }

    /// <summary>Lists the frames of the animation worked on, and has their pictures made again if they may look different now.</summary>
    private void FillStrip()
    {
        if (!ShowsStrip || PickedMarking != null)
            return;

        var hidden = _hidden.Count;
        foreach (var part in _hidden)
        {
            hidden = hidden * 31 + part;
        }

        // Bodies are never changed once made, so another one is what an edit leaves.
        (BodyRigData? Body, int Facing, (BodyRigTrigger, int) Motion, Color Skin, Color Eyes, int Hidden) now = (_doc.Body, Facing, _motion, Skin, Eyes, hidden);
        var changed = now != _pictured;
        if (changed && _doc.Body is { } body)
            _pictureBox = StudioThumbnail.SquareAround(body, Facing);

        _pictured = now;
        _poseRow.Refresh(MotionFrames?.Count ?? 0, _pose, changed);
    }

    private OwnedTexture? DrawPose(int pose)
    {
        if (_doc.Body is not { } body)
            return null;

        if (pose >= 0 && (MotionFrames is not { } frames || pose >= frames.Count))
            return null;

        var posed = pose < 0 ? body : BodyRigPose.Apply(body, MotionFrames![pose]);
        return StudioThumbnail.MakeFrame(_clyde, posed, _hidden, Facing, _pictureBox, Skin, Eyes);
    }
}
