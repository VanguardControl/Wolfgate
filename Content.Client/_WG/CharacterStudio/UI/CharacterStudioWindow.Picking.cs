using System.Linq;
using System.Numerics;
using Content.Client._WG.CustomMarkings;
using Content.Client._WG.CustomMarkings.UI;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Robust.Client.Graphics;
using Robust.Client.Input;

namespace Content.Client._WG.CharacterStudio.UI;

// Picking on the canvas. A click that doesn't move picks what is on top under the cursor, and clicking there again what is under
// that. A drag moves what it starts on: the thing picked if that is anywhere under the cursor, and otherwise the top one, which
// it picks. In Paint clicks draw, and picking takes Ctrl.
public sealed partial class CharacterStudioWindow
{
    /// <summary>How far the cursor has to go from where it was pressed for that to be a drag, in art pixels.</summary>
    private const float DragStart = 0.5f;

    /// <summary>How near an item's pin the cursor has to be to mean that item, whatever else is there.</summary>
    private const float PinRange = 1.2f;

    private static readonly Color HoverEdge = Color.White.WithAlpha(0.9f);

    /// <summary>Something on the canvas that can be picked: a layer, or an item in the mode that places them.</summary>
    public readonly record struct Target(StudioPick Layer, (BodyRigAnchorSlot Slot, int Part)? Item = null);

    /// <summary>The box around a target in the facing shown, and the sides of its pixels that face none of it.</summary>
    private sealed record Shape(UIBox2i Bounds, List<(Vector2i From, Vector2i To)> Edges);

    /// <summary>The shapes asked for since the canvas last changed; null for what shows nothing.</summary>
    private readonly Dictionary<Target, Shape?> _shapes = new();

    private bool[,]? _drawn;

    /// <summary>The order the body's parts are drawn in, found once for each change of the canvas.</summary>
    private int[]? _drawOrder;

    /// <summary>Where the button was pressed, while that may still be a click.</summary>
    private (Vector2i Pixel, Vector2 Point)? _press;

    /// <summary>Where the last click that picked something was, to go on to what is under that.</summary>
    private Vector2i? _clicked;

    /// <summary>What a click would pick now.</summary>
    private Target? _over;

    /// <summary>What a click would pick now, for the tests.</summary>
    public Target? Over => _over;

    /// <summary>What is picked, if the canvas shows it.</summary>
    private Target? Selected
    {
        get
        {
            if (_mode == StudioMode.Anchors)
                return PickedAnchor is { } item ? new Target(StudioPick.Body, item) : null;

            var hidden = _pick.Kind == StudioPickKind.Marking ? _hiddenMarkings : _hidden;
            return _pick.Kind == StudioPickKind.Body || hidden.Contains(_pick.Id) ? null : new Target(_pick);
        }
    }

    /// <summary>Whether clicks draw, so that picking takes Ctrl.</summary>
    private bool ClicksDraw => _mode == StudioMode.Draw && CanDraw;

    #region What is where

    /// <summary>All that could be picked at a pixel of the canvas, the top one first. What is hidden isn't there.</summary>
    /// <param name="layers">Whether layers are wanted in a mode that places items.</param>
    public List<Target> StackAt(Vector2i pixel, bool layers = false)
    {
        if (_mode == StudioMode.Anchors && !layers)
            return ItemsAt(pixel);

        var stack = new List<Target>();
        // A pin stands for its part, wherever that is drawn.
        if (_mode == StudioMode.Organs && !layers && OrganPlaceAt(pixel, _ => true) is { } place && _organParts.TryGetValue(place, out var pinned))
        {
            stack.Add(new Target(StudioPick.Part(pinned)));
            return stack;
        }

        // The body, and with it what it wears, isn't drawn.
        if (!_showBody.Pressed)
        {
            if (Selected is { Item: null } picked && Covers(picked, pixel))
                stack.Add(picked);

            return stack;
        }

        // Clothes and organs are about parts.
        var markings = layers || _mode is not (StudioMode.Clothing or StudioMode.Organs);
        if (markings)
            AddMarkings(false);

        if (ShownBody is { } body)
        {
            _drawOrder ??= CustomMarkingSystem.RigOrder(body, Facing);
            for (var i = _drawOrder.Length - 1; i >= 0; i--)
            {
                var part = new Target(StudioPick.Part(_drawOrder[i]));
                if (!_hidden.Contains(_drawOrder[i]) && Covers(part, pixel))
                    stack.Add(part);
            }
        }

        if (markings)
            AddMarkings(true);

        return stack;

        void AddMarkings(bool behind)
        {
            for (var i = _doc.Markings.Count - 1; i >= 0; i--)
            {
                var marking = _doc.Markings[i];
                var target = new Target(StudioPick.Marking(marking.Key));
                if (behind == (marking.PlacementAt(Facing) == CustomMarkingPlacement.Behind) && !_hiddenMarkings.Contains(marking.Key) && Covers(target, pixel))
                    stack.Add(target);
            }
        }
    }

    /// <summary>The items at a pixel: one whose pin is right there, then those with art there, or else the one with the nearest pin.</summary>
    private List<Target> ItemsAt(Vector2i pixel)
    {
        var stack = new List<Target>();
        if (_doc.Body is not { } body)
            return stack;

        var at = (Vector2) pixel + new Vector2(0.5f, 0.5f);
        var pins = new List<(Target Item, float Distance)>();
        // The picked one is drawn over the rest, but the order must not change with what is picked.
        for (var i = _anchorChoices.Count - 1; i >= 0; i--)
        {
            var (slot, part) = _anchorChoices[i];
            if (BodyRigRules.IsUnderwear(slot) && _anchorChoices[i] != PickedAnchor || PlaceOf(body, slot, part).Hidden)
                continue;

            var item = new Target(StudioPick.Body, _anchorChoices[i]);
            pins.Add((item, (FromBody(PinOf(body, slot, part)) - at).Length()));
            if (Covers(item, pixel))
                stack.Add(item);
        }

        var near = pins.Where(pin => pin.Distance <= PinRange).OrderBy(pin => pin.Distance).Select(pin => pin.Item).ToList();
        stack.RemoveAll(near.Contains);
        stack.InsertRange(0, near);
        if (stack.Count == 0 && GrabAnchor(pixel) is { } grabbed)
            stack.Add(new Target(StudioPick.Body, grabbed));

        return stack;
    }

    /// <summary>Whether something draws at a pixel of the canvas in the facing and frame shown.</summary>
    private bool Covers(Target target, Vector2i pixel)
    {
        return CoverOf(target) is { } covers && covers(pixel);
    }

    /// <summary>Tells which pixels something draws at. What that takes is looked up once, for asking about many pixels.</summary>
    private Func<Vector2i, bool>? CoverOf(Target target)
    {
        if (target.Item is { } item)
            return _doc.Body is { } dressed ? CoverOfItem(dressed, item.Slot, item.Part) : null;

        var facing = Facing;
        switch (target.Layer.Kind)
        {
            case StudioPickKind.Part when ShownBody is { } body && target.Layer.Id < body.Parts.Count:
                var part = body.Parts[target.Layer.Id];
                var by = Art.Size == body.Canvas ? Vector2i.Zero : new Vector2i(body.FrameX, body.FrameY);
                return pixel =>
                {
                    var at = pixel + by;
                    return CustomMarkingArt.InFrame(at.X, at.Y, body.Canvas) && BodyRigRules.Opaque(part, body.Canvas, facing, at.X, at.Y);
                };
            case StudioPickKind.Marking when _doc.Marking(target.Layer.Id)?.Art is { } art:
                var moved = Vector2i.Zero;
                if (_doc.Body is { } rig && art.Size != Art.Size)
                    moved = new Vector2i(rig.FrameX, rig.FrameY) * (art.Size < Art.Size ? -1 : 1);

                return pixel =>
                {
                    var at = pixel + moved;
                    return CustomMarkingArt.InFrame(at.X, at.Y, art.Size) && art.GetPixel(0, facing, at.X, at.Y).A != 0;
                };
            default:
                return null;
        }
    }

    /// <summary>Tells which pixels an item's sample draws at, as it is turned, flipped and sized there.</summary>
    private Func<Vector2i, bool>? CoverOfItem(BodyRigData body, BodyRigAnchorSlot slot, int part)
    {
        var place = PlaceOf(body, slot, part);
        if (place.Hidden || place.Size.X == 0 || place.Size.Y == 0)
            return null;

        var (textures, middle) = SampleOf(body, slot, part, place);
        if (textures.Count == 0 || _samples.OpaqueIn(slot, part >= 0 ? body.Parts[part] : null, place.Side(Facing), KindFor(slot)) is not { } opaque)
            return null;

        // The way DrawAnchors puts it there, backwards.
        var half = (Vector2) textures[0].Texture.Size / 2;
        var centre = FromBody(PinOf(body, slot, part) + place.Put(half - middle));
        return pixel =>
        {
            var on = BodyRigPose.Turned((Vector2) pixel + new Vector2(0.5f, 0.5f) - centre, -place.Turn);
            if (place.Flip)
                on.X = -on.X;

            return opaque(on / place.Size + half);
        };
    }

    /// <summary>The shape of something on the canvas, kept until the canvas changes.</summary>
    private Shape? ShapeOf(Target target)
    {
        if (_shapes.TryGetValue(target, out var known))
            return known;

        if (CoverOf(target) is not { } covers)
            return _shapes[target] = null;

        var size = Art.Size;
        var mask = new bool[size, size];
        int left = size, top = size, right = 0, bottom = 0;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (!covers(new Vector2i(x, y)))
                    continue;

                mask[x, y] = true;
                (left, top) = (Math.Min(left, x), Math.Min(top, y));
                (right, bottom) = (Math.Max(right, x + 1), Math.Max(bottom, y + 1));
            }
        }

        if (right == 0)
            return _shapes[target] = null;

        var edges = new List<(Vector2i From, Vector2i To)>();
        for (var y = top; y < bottom; y++)
        {
            for (var x = left; x < right; x++)
            {
                if (!mask[x, y])
                    continue;

                if (x == 0 || !mask[x - 1, y])
                    edges.Add((new Vector2i(x, y), new Vector2i(x, y + 1)));
                if (x == size - 1 || !mask[x + 1, y])
                    edges.Add((new Vector2i(x + 1, y), new Vector2i(x + 1, y + 1)));
                if (y == 0 || !mask[x, y - 1])
                    edges.Add((new Vector2i(x, y), new Vector2i(x + 1, y)));
                if (y == size - 1 || !mask[x, y + 1])
                    edges.Add((new Vector2i(x, y + 1), new Vector2i(x + 1, y + 1)));
            }
        }

        return _shapes[target] = new Shape(new UIBox2i(left, top, right, bottom), edges);
    }

    /// <summary>The pixels of the canvas that a part or marking in sight draws at, which the bar keeps off where it can.</summary>
    private bool[,] Drawn
    {
        get
        {
            if (_drawn != null)
                return _drawn;

            var size = Art.Size;
            _drawn = new bool[size, size];
            var layers = new List<Target>();
            for (var i = 0; i < (ShownBody?.Parts.Count ?? 0); i++)
            {
                if (!_hidden.Contains(i))
                    layers.Add(new Target(StudioPick.Part(i)));
            }

            foreach (var marking in _doc.Markings)
            {
                if (!_hiddenMarkings.Contains(marking.Key))
                    layers.Add(new Target(StudioPick.Marking(marking.Key)));
            }

            foreach (var layer in layers)
            {
                if (CoverOf(layer) is not { } covers)
                    continue;

                for (var y = 0; y < size; y++)
                {
                    for (var x = 0; x < size; x++)
                    {
                        _drawn[x, y] |= covers(new Vector2i(x, y));
                    }
                }
            }

            return _drawn;
        }
    }

    /// <summary>What is on the canvas changed, or what it shows it in.</summary>
    private void ForgetShapes()
    {
        _shapes.Clear();
        _drawn = null;
        _drawOrder = null;
    }

    #endregion

    #region Clicking

    /// <summary>What a click at a pixel picks: the top thing there, or what is under the one picked if that was clicked right here before.</summary>
    private Target? NextAt(Vector2i pixel, bool layers)
    {
        var stack = StackAt(pixel, layers);
        if (stack.Count == 0)
            return null;

        var again = _clicked is { } last && Math.Abs(last.X - pixel.X) <= 1 && Math.Abs(last.Y - pixel.Y) <= 1;
        var picked = layers && _mode == StudioMode.Anchors ? new Target(_pick) : Selected;
        var at = again && picked is { } now ? stack.IndexOf(now) : -1;
        return stack[(at + 1) % stack.Count];
    }

    /// <summary>Picks what a click at a pixel means, or the whole body where there is nothing.</summary>
    private void ClickAt(Vector2i pixel, bool layers = false)
    {
        var next = NextAt(pixel, layers);
        if (next is { } target)
            PickTarget(target);
        else if (_mode != StudioMode.Anchors || layers)
            PickTarget(new Target(StudioPick.Body));

        // Set last, as picking may show another room's canvas.
        _clicked = pixel;
        HoverAgain();
    }

    /// <summary>Picks something from the canvas, in the room that is open if that has any use for it.</summary>
    private void PickTarget(Target target)
    {
        if (target.Item is { } item)
            PickAnchor(item);
        else
            Pick(target.Layer, _room == StudioRoom.Check);
    }

    /// <summary>The button was let go: a press that never became a drag was a click.</summary>
    private void OnStrokeEnded()
    {
        var press = _press;
        EndStroke();
        if (press is { } click)
            ClickAt(click.Pixel);
        else
            FillBar();
    }

    /// <summary>Begins to move what is under a pixel. Where there is nothing, moves the art picked, wherever that is.</summary>
    private void StartDrag(Vector2i pixel)
    {
        var stack = StackAt(pixel);
        var target = Selected is { } picked && (stack.Contains(picked) || stack.Count == 0 && picked.Item == null)
            ? picked
            : stack.Count > 0 ? stack[0] : (Target?) null;
        if (target is not { } moved)
            return;

        if (moved != Selected)
            PickTarget(moved);

        // What was picked may be something that can't be moved here, such as a part while the body stands in Animate.
        if (_mode == StudioMode.Arrange && moved.Item == null)
        {
            _stroking = true;
            _dragArt = Art.Clone();
        }
        else if (moved.Item != null)
        {
            _dragAnchor = moved.Item;
        }
        else
        {
            return;
        }

        _dragFrom = pixel;
        _over = null;
        FillBar();
    }

    #endregion

    #region Hovering

    /// <summary>The cursor got to another pixel: finds what a click would pick there. Nothing is looked for while it rests.</summary>
    private void OnHover()
    {
        HoverWith(_input.IsKeyDown(Keyboard.Key.Control));
    }

    private void HoverWith(bool ctrl)
    {
        var over = _canvas.Hover is { } pixel && !_stroking && _dragFrom == null && _mode != StudioMode.Frame
                   && (!ClicksDraw || ctrl)
            ? NextAt(pixel, ClicksDraw)
            : null;
        if (over == _over)
            return;

        _over = over;
        ShowHeading();
    }

    /// <summary>Looks again once something changed under a cursor that didn't move.</summary>
    private void HoverAgain()
    {
        OnHover();
        ShowHeading();
    }

    /// <summary>Says over the canvas which side it shows, and what a click would pick.</summary>
    private void ShowHeading()
    {
        var side = Loc.GetString(FacingNames[Facing]);
        _canvasHeading.Text = _over is { } over ? Loc.GetString("wg-studio-view-over", ("view", side), ("name", NameOf(over))) : side;
    }

    private string NameOf(Target target)
    {
        if (target.Item is { } item)
            return AnchorName(item);

        return target.Layer.Kind switch
        {
            StudioPickKind.Part when _doc.Body is { } body && target.Layer.Id < body.Parts.Count => PartName(target.Layer.Id),
            StudioPickKind.Marking when _doc.Marking(target.Layer.Id) is { } marking => MarkingName(marking),
            _ => Loc.GetString("wg-studio-whole-body"),
        };
    }

    /// <summary>Outlines what a click would pick, or the layer whose row the cursor is over, and boxes what is picked.</summary>
    private void DrawPicks(DrawingHandleScreen handle, float cell)
    {
        // It is being moved, and its shape is as it was.
        if (_dragFrom != null || _stroking)
            return;

        if (ShowsBar && Selected is { } selected && ShapeOf(selected) is { } box)
        {
            var bounds = box.Bounds;
            var colour = RoomLooks[_room].Colour;
            var line = MathF.Max(1, MathF.Round(UIScale * 1.5f));
            var around = new UIBox2(bounds.Left * cell - line, bounds.Top * cell - line, bounds.Right * cell + line, bounds.Bottom * cell + line);
            handle.DrawRect(new UIBox2(around.Left, around.Top, around.Right, around.Top + line), colour);
            handle.DrawRect(new UIBox2(around.Left, around.Bottom - line, around.Right, around.Bottom), colour);
            handle.DrawRect(new UIBox2(around.Left, around.Top, around.Left + line, around.Bottom), colour);
            handle.DrawRect(new UIBox2(around.Right - line, around.Top, around.Right, around.Bottom), colour);
        }

        var over = _over ?? (_hovered is { Kind: not StudioPickKind.Body } row ? new Target(row) : null);
        if (over is not { } hovered || ShapeOf(hovered) is not { } shape)
            return;

        foreach (var (from, to) in shape.Edges)
        {
            handle.DrawLine((Vector2) from * cell, (Vector2) to * cell, HoverEdge);
        }
    }

    #endregion
}
