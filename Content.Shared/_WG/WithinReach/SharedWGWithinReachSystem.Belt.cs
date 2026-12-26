using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.WithinReach;

// What belongs in a belt.
public abstract partial class SharedWGWithinReachSystem
{
    /// <summary>
    /// Whether anything says what belongs in a belt: its whitelist, the things it shows when they hang on it, or a
    /// <see cref="WGBeltContentsPrototype"/>.
    /// </summary>
    public bool HasContentsOfItsOwn(EntityUid belt)
    {
        return TryComp<StorageComponent>(belt, out var storage) &&
               (storage.Whitelist != null || TryComp<ItemMapperComponent>(belt, out var shown) && shown.MapLayers.Count > 0 ||
                ContentsOf(belt) != WGItemKinds.None);
    }

    /// <summary>Whether an item belongs in a belt. If it has a whitelist, that is for the storage to say.</summary>
    public bool BelongsIn(EntityUid belt, EntityUid item)
    {
        if (!TryComp<StorageComponent>(belt, out var storage))
            return false;

        if (storage.Whitelist != null)
            return _whitelists.IsWhitelistPass(storage.Whitelist, item);

        if ((_itemKinds.KindsOf(item) & ContentsOf(belt)) != 0)
            return true;

        if (!TryComp<ItemMapperComponent>(belt, out var shown))
            return false;

        foreach (var layer in shown.MapLayers.Values)
        {
            if (_whitelists.IsWhitelistPass(layer.Whitelist, item))
                return true;
        }

        return false;
    }

    private WGItemKinds ContentsOf(EntityUid belt)
    {
        var kinds = WGItemKinds.None;
        if (MetaData(belt).EntityPrototype is not { } prototype)
            return kinds;

        foreach (var contents in _prototypes.EnumeratePrototypes<WGBeltContentsPrototype>())
        {
            if (IsOneOf(prototype.ID, contents.Belts))
                kinds |= contents.Kinds;
        }

        return kinds;
    }

    private bool IsOneOf(string id, HashSet<EntProtoId> belts)
    {
        if (belts.Contains(id))
            return true;

        foreach (var (parent, _) in _prototypes.EnumerateAllParents<EntityPrototype>(id))
        {
            if (belts.Contains(parent))
                return true;
        }

        return false;
    }
}
