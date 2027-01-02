using Content.Client.Clickable;
using Content.Shared._WG.Cathedral.Rooms;
using Robust.Shared.Containers;

namespace Content.Client._WG.Cathedral.Rooms;

/// <summary>What lies behind a case's glass can't be clicked, so that a click at it is one at the case.</summary>
public sealed partial class WGReliquaryCaseSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EntInsertedIntoContainerMessage>(OnIn);
        SubscribeLocalEvent<EntRemovedFromContainerMessage>(OnOut);
    }

    private void OnIn(EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == WGReliquary.Inside)
            RemComp<ClickableComponent>(args.Entity);
    }

    private void OnOut(EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == WGReliquary.Inside && !TerminatingOrDeleted(args.Entity))
            EnsureComp<ClickableComponent>(args.Entity);
    }
}
