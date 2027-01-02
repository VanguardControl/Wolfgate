using Content.Shared.Interaction.Components;
using Content.Shared.Item;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.Shared._WG.Surgery;

/// <summary>Validation and item preparation shared by cavity insertion paths.</summary>
public static class SurgicalCavityHelper
{
    /// <summary>Whether an item may be placed into a chest cavity by this user, or without one.</summary>
    public static bool IsInsertable(IEntityManager entities, EntityUid? user, EntityUid item)
    {
        if (!entities.TryGetComponent<ItemComponent>(item, out var itemComp))
            return false;

        if (itemComp.Size.Id is not ("Tiny" or "Small"))
            return false;

        // A cyborg module item is unremoveable but inserts a ghost copy, leaving the module tool in place.
        return !entities.HasComponent<UnremoveableComponent>(item) ||
               user is { } actor && entities.HasComponent<BorgChassisComponent>(actor);
    }

    /// <summary>
    /// Returns the entity to insert: the original for ordinary items, or a disposable copy for an
    /// unremoveable cyborg module item. Returns null when nothing can be inserted.
    /// </summary>
    public static EntityUid? PrepareForCavity(IEntityManager entities, EntityUid user, EntityUid item, MapCoordinates coordinates)
    {
        if (!IsInsertable(entities, user, item))
            return null;

        if (!entities.HasComponent<UnremoveableComponent>(item))
            return item;

        if (!entities.HasComponent<BorgChassisComponent>(user))
            return null;

        if (entities.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID is not { } prototypeId)
            return null;

        var copy = entities.Spawn(prototypeId, coordinates);
        if (entities.HasComponent<UnremoveableComponent>(copy))
            entities.RemoveComponent<UnremoveableComponent>(copy);

        entities.EnsureComponent<WGGhostCavityItemComponent>(copy);
        return copy;
    }
}
