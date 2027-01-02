using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared._WG.Asf;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.Asf;

/// <summary>An arrow that turns with the view, and what it points to, under the item's own coordinates if it shows them.</summary>
public sealed class WGBearingControl : BoxContainer
{
    private readonly Entity<WGBearingComponent> _item;
    private readonly IEntityManager _entities;
    private readonly IEyeManager _eye;
    private readonly SharedTransformSystem _transform;
    private readonly Arrow _arrow = new() { MinSize = new Vector2(14, 14), VerticalAlignment = VAlignment.Center };
    private readonly Label _label = new() { StyleClasses = { StyleNano.StyleClassItemStatus } };
    private readonly Label _position = new() { StyleClasses = { StyleNano.StyleClassItemStatus } };

    public WGBearingControl(Entity<WGBearingComponent> item)
    {
        _item = item;
        _entities = IoCManager.Resolve<IEntityManager>();
        _eye = IoCManager.Resolve<IEyeManager>();
        _transform = _entities.System<TransformSystem>();
        Orientation = LayoutOrientation.Vertical;
        _position.Visible = item.Comp.ShowPosition;
        AddChild(_position);
        AddChild(new BoxContainer { SeparationOverride = 4, Children = { _arrow, _label } });
        Refresh();
    }

    /// <inheritdoc/>
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Refresh();
    }

    private void Refresh()
    {
        var bearing = _item.Comp;
        if (bearing.Deleted || !_entities.EntityExists(_item))
        {
            Visible = false;
            return;
        }

        var here = _transform.GetMapCoordinates(_item);
        if (bearing.ShowPosition)
            _position.Text = Loc.GetString("wg-asf-bearing-position", ("x", (int) here.X), ("y", (int) here.Y));

        if (bearing.Target is not { } target || target.MapId != here.MapId)
        {
            _arrow.Visible = false;
            _label.Text = bearing.Idle is { } idle ? Loc.GetString(idle) : string.Empty;
            return;
        }

        var offset = target.Position - here.Position;
        var distance = offset.Length();
        var turned = _eye.CurrentEye.Rotation.RotateVec(offset);
        _arrow.Visible = distance > 1f;
        _arrow.Direction = new Vector2(turned.X, -turned.Y);

        var label = bearing.Label is { } id ? Loc.GetString(id) : string.Empty;
        _label.Text = bearing.ShowDistance
            ? Loc.GetString("wg-asf-bearing", ("target", label), ("distance", (int) MathF.Round(distance)))
            : label;
    }

    /// <summary>A small needle, drawn towards a direction on the screen.</summary>
    private sealed class Arrow : Control
    {
        private static readonly Color Lit = Color.FromHex("#7FE3E0");
        private static readonly Color Shade = Color.FromHex("#3E9AA6");

        private readonly Vector2[] _left = new Vector2[3];
        private readonly Vector2[] _right = new Vector2[3];

        public Vector2 Direction;

        /// <inheritdoc/>
        protected override void Draw(DrawingHandleScreen handle)
        {
            if (Direction.LengthSquared() < 0.0001f)
                return;

            var centre = (Vector2) PixelSize / 2f;
            var reach = MathF.Min(centre.X, centre.Y);
            var along = Direction.Normalized() * reach;
            var across = new Vector2(-along.Y, along.X) * 0.75f;
            var tip = centre + along;
            var notch = centre - along * 0.6f;
            (_left[0], _left[1], _left[2]) = (tip, centre - along + across, notch);
            (_right[0], _right[1], _right[2]) = (tip, notch, centre - along - across);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _left, Lit);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _right, Shade);
        }
    }
}
