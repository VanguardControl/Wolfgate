using System.Linq;
using System.Numerics;
using Content.Client._WG.PlayerPanel.Inventory;
using Content.Shared._WG.PlayerPanel.Inventory;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;

namespace Content.Client._WG.PlayerPanel.Sections;

// Dragging a thing onto a slot, a bag, the floor or the viewer's own hands.
public sealed partial class WGInventoryControl
{
    [Dependency] private IInputManager _input = default!;

    /// <summary>How far the mouse has to move with the button down before it is a drag and no click.</summary>
    private const float DeadZone = 5;

    private WGCarriedItem? _grabbed;
    private Vector2 _grabbedAt;
    private LayeredTextureRect? _shadow;
    private IWGCarriedTarget? _aim;

    private void Grab(WGCarriedItem item)
    {
        EndDrag();
        // What can't be taken away can't be dragged either; its buttons say why.
        if (item.Held != null)
            return;

        _grabbed = item;
        _grabbedAt = _input.MouseScreenPosition.Position;
    }

    private void LetGo(GUIBoundKeyEventArgs args)
    {
        var item = _shadow == null ? null : _grabbed;
        var target = item == null ? null : TargetAt(args.PointerLocation);
        EndDrag();
        if (item == null || target?.Drop is not { } drop)
            return;

        DropOn(item.Uid, drop);
        args.Handle();
    }

    /// <summary>Lets go of a thing over a target, for tests as well.</summary>
    public void DropOn(NetEntity item, WGCarriedDrop drop)
    {
        // Onto itself, or where it is already, is no move.
        if (_data == null || IsIn(_data, item, drop.Place))
            return;

        if (drop.Place is { } place)
            Run(WGCarriedIds.Move, new WGCarriedMoveArgs(item, place));
        else
            Run(WGCarriedIds.Take, new WGCarriedItemArgs(item));
    }

    private static bool IsIn(WGCarriedData data, NetEntity item, WGCarriedPlace? place)
    {
        return place switch
        {
            null => false,
            { Kind: WGCarriedKind.Inside } => place.Holder == item
                                              || data.Open.Any(branch => branch.Holder == place.Holder && branch.Items.Any(inside => inside.Uid == item)),
            { Kind: WGCarriedKind.Floor } => data.Floor?.Items.Any(lying => lying.Uid == item) ?? false,
            _ => data.Spots.Any(spot => spot.Place == place && spot.Item?.Uid == item),
        };
    }

    private void UpdateDrag()
    {
        if (_grabbed is not { } item)
            return;

        // Let go of where nothing heard it.
        if (!_input.IsKeyDown(Keyboard.Key.MouseLeft) || !VisibleInTree)
        {
            EndDrag();
            return;
        }

        var mouse = _input.MouseScreenPosition;
        if (_shadow == null)
        {
            if ((mouse.Position - _grabbedAt).Length() < DeadZone)
                return;

            _shadow = new LayeredTextureRect
            {
                Textures = _looks.PictureOf(item.Prototype),
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                CanShrink = true,
                SetSize = new Vector2(40, 40),
                MouseFilter = MouseFilterMode.Ignore,
                Modulate = Color.White.WithAlpha(0.8f),
            };
            UserInterfaceManager.PopupRoot.AddChild(_shadow);
        }

        LayoutContainer.SetPosition(_shadow, mouse.Position / UserInterfaceManager.PopupRoot.UIScale - _shadow.SetSize / 2);
        var target = TargetAt(mouse);
        if (target == _aim)
            return;

        _aim?.SetAimed(false);
        _aim = target;
        _aim?.SetAimed(true);
    }

    private IWGCarriedTarget? TargetAt(ScreenCoordinates at)
    {
        for (var control = UserInterfaceManager.MouseGetControl(at); control != null; control = control.Parent)
        {
            if (control is IWGCarriedTarget { Drop: not null } target)
                return target;
        }

        return null;
    }

    private void EndDrag()
    {
        _aim?.SetAimed(false);
        _aim = null;
        _shadow?.Orphan();
        _shadow = null;
        _grabbed = null;
    }
}
