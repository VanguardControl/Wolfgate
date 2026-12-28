using Content.Shared._WG.Blueprints;

namespace Content.Server._Mono.Persistence;

public sealed partial class PersistentProfileSystem
{
    [Dependency] private WGRelicPrintSystem _wgRelics = default!;

    /// <summary>
    /// Whether an item may be kept for the next round: not one printed from a relic pattern. Any such item inside it is
    /// removed first; this runs once the round is over.
    /// </summary>
    private bool WGKeepsItem(EntityUid item)
    {
        if (HasComp<WGRelicPrintComponent>(item))
            return false;

        foreach (var held in _wgRelics.Contents(item))
        {
            if (!Deleted(held) && HasComp<WGRelicPrintComponent>(held))
                Del(held);
        }

        return true;
    }
}
