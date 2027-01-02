using Content.Shared.Projectiles;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;

namespace Content.Client._WG.Cathedral.Land;

/// <summary>
/// Whoever pulls a leech or a knife out of themselves has it in their hand and no longer on them. The engine only looks at that
/// when a thing goes from one entity to another, and this one was theirs before.
/// </summary>
public sealed partial class WGPulledOutSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EmbeddableProjectileComponent, EntGotInsertedIntoContainerMessage>(OnStored);
    }

    private void OnStored(Entity<EmbeddableProjectileComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (!args.Container.ShowContents && TryComp<SpriteComponent>(ent, out var sprite))
            _sprites.SetContainerOccluded((ent.Owner, sprite), true);
    }
}
