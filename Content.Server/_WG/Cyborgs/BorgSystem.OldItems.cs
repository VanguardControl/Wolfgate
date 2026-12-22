using System.Linq;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;

namespace Content.Server.Silicons.Borgs;

public sealed partial class BorgSystem
{
    [Dependency] private SharedTransformSystem _wgTransform = default!;

    /// <summary>
    /// Swaps the built-in items of a module saved on a ship before its prototype changed. What a removed item stores,
    /// such as the parts in an RPED, is put down by the cyborg.
    /// </summary>
    private void WgReplaceOldItems(EntityUid chassis, EntityUid module, ItemBorgModuleComponent comp)
    {
        if (!comp.ItemsCreated)
            return;

        var missing = new List<string>(comp.Items);
        var removed = comp.ProvidedContainer.ContainedEntities
            .Where(item => Prototype(item)?.ID is not { } id || !missing.Remove(id))
            .ToArray();

        // Without an old item to replace, a missing one was used up.
        if (removed.Length == 0)
            return;

        foreach (var item in removed)
        {
            if (TryComp<StorageComponent>(item, out var storage))
            {
                foreach (var stored in storage.Container.ContainedEntities.ToArray())
                {
                    _container.Remove(stored, storage.Container, reparent: false, force: true);
                    _wgTransform.DropNextTo(stored, chassis);
                }
            }

            Del(item);
        }

        foreach (var id in missing)
        {
            TrySpawnInContainer(id, module, comp.ProvidedContainerId, out _);
        }
    }
}
