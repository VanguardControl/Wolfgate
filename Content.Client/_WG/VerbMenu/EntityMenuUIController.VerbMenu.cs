using System.Numerics;
using Robust.Shared.Map;

namespace Content.Client.ContextMenu.UI;

public sealed partial class EntityMenuUIController
{
    /// <summary>The point the open menu was asked for.</summary>
    private MapCoordinates _wgOpenedAt;

    /// <summary>How far that point was from each listed entity.</summary>
    private readonly Dictionary<EntityUid, Vector2> _wgOffsets = new();

    private void WgRememberPoint(List<EntityUid> entities, MapCoordinates? at)
    {
        _wgOffsets.Clear();
        _wgParents.Clear();
        _wgOpenedAt = at ?? default;
        foreach (var entity in entities)
        {
            if (!_entityManager.TryGetComponent(entity, out TransformComponent? xform))
                continue;

            _wgParents[entity] = xform.ParentUid;
            if (at is { } point && xform.MapID == point.MapId)
                _wgOffsets[entity] = point.Position - _xform.GetWorldPosition(xform);
        }
    }

    /// <summary>Gives an entity's element its verb menu, made once it is opened.</summary>
    private void WgAddVerbMenu(EntityMenuElement element, EntityUid entity)
    {
        element.SubMenuFactory = () =>
        {
            var menu = new ContextMenuPopup(_context, element);
            menu.OnPopupOpen += () => _verb.OpenVerbMenu(entity, popup: menu);
            menu.OnPopupHide += () => _context.WgClear(menu.MenuBody);
        };
    }
}
