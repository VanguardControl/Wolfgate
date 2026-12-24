using Content.Shared._NF.Interaction.Components;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;

namespace Content.Shared._WG.Cyborgs;

/// <summary>Raised directed on the hand owner after a placeholder replaces a dropped item.</summary>
public sealed class WgHandPlaceholderSwappedEvent : EntityEventArgs
{
    public WgHandPlaceholderSwappedEvent(EntityUid item, EntityUid placeholder)
    {
        Item = item;
        Placeholder = placeholder;
    }

    public EntityUid Item { get; }

    public EntityUid Placeholder { get; }
}

/// <summary>Raised directed on the holder before an empty hand placeholder picks up a target.</summary>
[ByRefEvent]
public struct WgHandPlaceholderRangedInteractEvent
{
    public WgHandPlaceholderRangedInteractEvent(Entity<HandPlaceholderComponent> placeholder, BeforeRangedInteractEvent args)
    {
        Placeholder = placeholder;
        Args = args;
    }

    public Entity<HandPlaceholderComponent> Placeholder { get; }

    public BeforeRangedInteractEvent Args { get; }

    public bool Handled { get; set; }
}
