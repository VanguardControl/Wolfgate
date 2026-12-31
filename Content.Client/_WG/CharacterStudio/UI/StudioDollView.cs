using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>A doll as the game draws it, at the largest whole zoom its body's canvas fits in.</summary>
public sealed class StudioDollView : Control
{
    private const float Side = 128;

    /// <summary>How far apart the lines of the ground are, in pixels of the canvas: half a tile.</summary>
    private const int GroundStep = 16;

    private static readonly Color GroundColour = Color.White.WithAlpha(0.15f);

    private readonly bool _crop;
    private readonly IEntityManager _entMan;
    private readonly SpriteSystem _sprites;
    private readonly BodyRigSystem _bodies;
    public EntityUid? Doll;

    /// <summary>The side the doll shows.</summary>
    public Direction Facing;

    public int Canvas = BodyRigRules.FrameSize;

    /// <summary>The human frame's corner on the canvas. Its middle is where the doll stands.</summary>
    public Vector2i Frame;

    /// <summary>The place on the canvas to show in the middle of a view narrower than it; its own middle if none.</summary>
    public Vector2? Middle;

    /// <param name="size">The view's size, for one that shows less of the canvas than its width; a square otherwise.</param>
    public StudioDollView(IEntityManager entMan, Direction facing, Vector2? size = null)
    {
        _entMan = entMan;
        _sprites = entMan.System<SpriteSystem>();
        _bodies = entMan.System<BodyRigSystem>();
        _crop = size != null;
        Facing = facing;
        MinSize = size ?? new Vector2(Side, Side);
        // The button it sits in takes the clicks.
        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (Doll is not { } doll || !_entMan.EntityExists(doll))
            return;

        var zoom = MathF.Max(1, MathF.Floor((_crop ? PixelSize.Y : MathF.Min(PixelSize.X, PixelSize.Y)) / (float) Canvas));
        var half = BodyRigRules.FrameSize / 2f;
        var fromMiddle = new Vector2(Frame.X + half, Frame.Y + half) - (Middle ?? new Vector2(Canvas, Canvas) / 2);
        var at = (Vector2) PixelSize / 2 + fromMiddle * zoom;

        if (_bodies.GroundOf(doll) is { } gone)
            DrawGround(handle, at, zoom, (float) gone);

        // Nothing else draws a doll, so its layers would otherwise wait to be updated.
        _sprites.ForceUpdate(doll);
        handle.DrawEntity(doll, at, new Vector2(zoom, zoom), Angle.Zero, Angle.Zero, Facing);
    }

    /// <summary>Draws the ground a doll walks over, which goes by as fast as its feet should go back.</summary>
    /// <param name="middle">Where the doll stands.</param>
    private void DrawGround(DrawingHandleScreen handle, Vector2 middle, float zoom, float gone)
    {
        var towards = Facing.ToVec();
        var across = towards.X != 0;
        // Down is positive here.
        var by = (across ? -towards.X : towards.Y) * gone;
        var from = across ? middle.X : middle.Y;
        var size = across ? PixelSize.X : PixelSize.Y;
        var step = GroundStep * zoom;
        for (var at = (from + by * zoom) % step - step; at < size; at += step)
        {
            var line = MathF.Floor(at);
            handle.DrawRect(across ? new UIBox2(line, middle.Y, line + zoom, PixelSize.Y) : new UIBox2(0, line, PixelSize.X, line + zoom), GroundColour);
        }
    }
}
