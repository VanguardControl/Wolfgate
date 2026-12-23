using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;

namespace Content.Server._WG.RaceReptilian;

/// <summary>What keeps a lizard from using any of its body's abilities, and says so.</summary>
public sealed partial class WGReptilianReadySystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>
    /// Whether the body can't act now, with a popup that says why. <paramref name="whileDowned"/> lets a body that is
    /// badly hurt but awake act from the floor.
    /// </summary>
    public bool Refuses(EntityUid uid, bool whileDowned = false)
    {
        if (Reason(uid, whileDowned) is not { } reason)
            return false;

        Tell(uid, reason);
        return true;
    }

    /// <summary>A refusal or a notice only the lizard itself sees.</summary>
    public void Tell(EntityUid uid, LocId text)
    {
        _popup.PopupEntity(Loc.GetString(text), uid, uid);
    }

    private LocId? Reason(EntityUid uid, bool whileDowned)
    {
        if (_mobState.IsIncapacitated(uid) || HasComp<SleepingComponent>(uid))
            return "wg-reptilian-refuse-out";

        if (HasComp<StunnedComponent>(uid))
            return "wg-reptilian-refuse-stunned";

        if (TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0)
            return "wg-reptilian-refuse-cuffed";

        if (!whileDowned && HasComp<WolfmedDownedComponent>(uid))
            return "wg-reptilian-refuse-downed";

        return null;
    }
}
