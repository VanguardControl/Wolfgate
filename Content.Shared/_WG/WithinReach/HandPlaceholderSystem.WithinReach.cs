using Content.Shared._NF.Interaction.Components;

namespace Content.Shared._NF.Interaction.Systems;

public sealed partial class HandPlaceholderSystem
{
    /// <summary>
    /// Whether any gripper hand a cyborg has out is made for an item, full or empty. What none of them takes it can't move
    /// from place to place either.
    /// </summary>
    public bool WgAnyHandTakes(EntityUid user, EntityUid item)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            var placeholder = TryComp<HandPlaceholderRemoveableComponent>(held, out var full) ? full.Placeholder : held;
            if (TryComp<HandPlaceholderComponent>(placeholder, out var hand) && !_whitelist.IsWhitelistFail(hand.Whitelist, item))
                return true;
        }

        return false;
    }
}
