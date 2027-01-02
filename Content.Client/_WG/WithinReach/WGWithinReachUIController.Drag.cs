using System.Numerics;
using Content.Client._WG.WithinReach.UI;
using Content.Client.Interaction;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Hands.Controls;
using Content.Client.UserInterface.Systems.Storage.Controls;
using Content.Shared._WG.WithinReach;
using Content.Shared.Storage;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Map;

namespace Content.Client._WG.WithinReach;

// The pointer on the window: what it lights up in the room, and dragging things out.
public sealed partial class WGWithinReachUIController
{
    private DragDropHelper<WGReachRow> _drag = default!;
    private SpriteView? _ghost;
    private WGReachHighlightOverlay? _highlight;
    private bool _held;

    private void InitializeDrag()
    {
        _drag = new DragDropHelper<WGReachRow>(BeginDrag, ContinueDrag, HideGhost);
    }

    /// <summary>Lights up what the pointer is on. Returns whether it is on the list, so that the rows hold still.</summary>
    private bool UpdateHover()
    {
        WGReachRow? row = null;
        WGReachPlaceId? place = null;
        _held = false;
        for (var control = UIManager.CurrentlyHovered; control != null; control = control.Parent)
        {
            if (control is WGReachRowControl shown)
                row = shown.Row;
            else if (control is WGReachRailButton button)
                place = button.Place;
            else if (control == Window?.Items)
                _held = true;
        }

        // While a row is dragged, the list holds still as well.
        _held |= _drag.IsDragging;
        if (row != null)
            Highlight(row.Items);
        else if (place is { Owner.Valid: true } known)
            Highlight(new[] { known.Owner });
        else
            HighlightNothing();

        return _held;
    }

    private void Highlight(IReadOnlyList<EntityUid> items)
    {
        if (_highlight == null)
        {
            _highlight = new WGReachHighlightOverlay(EntityManager);
            _overlays.AddOverlay(_highlight);
        }

        _highlight.Color = Accent();
        _highlight.Targets.Clear();
        if (_player.LocalEntity is not { } user)
            return;

        foreach (var uid in items)
        {
            // Something in a bag isn't in the room to be shown. What was hidden since the last refresh mustn't be.
            if (!EntityManager.Deleted(uid) && _reach.IsPlaced(uid) && !_reach.IsHidden(user, uid))
                _highlight.Targets.Add(uid);
        }
    }

    private void HighlightNothing()
    {
        if (_highlight == null)
            return;

        _overlays.RemoveOverlay(_highlight);
        _highlight = null;
    }

    private void StartDrag(WGReachRow row)
    {
        _drag.MouseDown(row);
    }

    private void UpdateDrag(float frameTime)
    {
        _drag.Update(frameTime);
    }

    private void StopDrag()
    {
        _drag.EndDrag();
    }

    private bool BeginDrag()
    {
        if (_drag.Dragged is not { Gone: false } row)
            return false;

        _ghost = new SpriteView(row.Items[0], EntityManager)
        {
            SetSize = new Vector2(32),
            OverrideDirection = Direction.South,
        };
        UIManager.PopupRoot.AddChild(_ghost);
        return ContinueDrag(0f);
    }

    private bool ContinueDrag(float frameTime)
    {
        if (_ghost == null)
            return false;

        LayoutContainer.SetPosition(_ghost, UIManager.MousePositionScaled.Position - new Vector2(16));
        return true;
    }

    private void HideGhost()
    {
        _ghost?.Orphan();
        _ghost = null;
    }

    /// <summary>The mouse went up: drops the row's first thing where the pointer is. False if it was only a click.</summary>
    private bool EndDrag(WGReachRow row, ScreenCoordinates at)
    {
        var dragged = _drag.IsDragging;
        _drag.EndDrag();
        if (dragged && !row.Gone)
            DropAt(row.Items[0], at);

        return dragged;
    }

    /// <summary>Drops a thing on a hand, a bag, a place in the column or a point in the room.</summary>
    private void DropAt(EntityUid item, ScreenCoordinates at)
    {
        for (var control = UIManager.MouseGetControl(at); control != null; control = control.Parent)
        {
            switch (control)
            {
                case WGReachRailButton button:
                    SendTo(button.Place, new[] { item });
                    return;

                case WGWithinReachWindow:
                    return;

                // A bag in a hand takes it in, as a worn one does.
                case HandButton { Entity: { } held } when EntityManager.HasComponent<StorageComponent>(held):
                    Request(WGReachAction.Store, new[] { item }, held);
                    return;

                case HandButton hand:
                    Request(WGReachAction.Hand, new[] { item }, hand: hand.SlotName);
                    return;

                case SlotControl { Entity: { } worn }:
                    Request(WGReachAction.Store, new[] { item }, worn);
                    return;

                case StorageWindow { StorageEntity: { } storage }:
                    Request(WGReachAction.Store, new[] { item }, storage);
                    return;

                case IViewportControl view:
                    DropInRoom(item, view.PixelToMap(at.Position));
                    return;
            }
        }
    }

    private void DropInRoom(EntityUid item, MapCoordinates at)
    {
        if (at.MapId == MapId.Nullspace)
            return;

        // In a crate, things have to lie near the middle to be shut in.
        foreach (var place in _reach.Places)
        {
            if (place.Id.Kind != WGReachPlaceKind.Crate || EntityManager.Deleted(place.Id.Owner))
                continue;

            var crate = _transform.GetMapCoordinates(place.Id.Owner);
            if (crate.MapId != at.MapId || Vector2.DistanceSquared(crate.Position, at.Position) > 0.25f)
                continue;

            Request(WGReachAction.Place, new[] { item }, place.Id.Owner);
            return;
        }

        // Said as a point of the ship, as a point of the map is behind it by the time the server hears of it.
        if (_player.LocalEntity is { } user)
            Request(WGReachAction.Drop, new[] { item }, at: _reach.Anchor(user, at));
    }
}
