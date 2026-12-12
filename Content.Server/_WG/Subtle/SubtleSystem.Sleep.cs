using Content.Shared.Administration;
using Content.Shared.Bed.Sleep;

namespace Content.Server._WG.Subtle;

public sealed partial class SubtleSystem
{
    /// <summary>
    /// Whether the body can send a subtle emote: whenever it can emote, and also while asleep or knocked out, as long as
    /// it isn't critical or dead (#1538).
    /// </summary>
    public bool CanSubtle(EntityUid uid)
    {
        if (_actionBlocker.CanEmote(uid))
            return true;

        return HasComp<SleepingComponent>(uid)
            && _mobState.IsAlive(uid)
            && !HasComp<AdminFrozenComponent>(uid);
    }
}
