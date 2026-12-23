using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;

namespace Content.Server._WG.RaceChitinid;

/// <summary>Whether a Chitinid's body is free to do what a Chitinid does, and why not.</summary>
public sealed partial class WGChitinidBodySystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    /// <summary>Whether it is awake, uncuffed and on its feet, telling it why not.</summary>
    public bool CanAct(EntityUid uid)
    {
        if (Refusal(uid) is not { } refusal)
            return true;

        Tell(uid, Loc.GetString(refusal));
        return false;
    }

    /// <summary>A line only this body's player sees.</summary>
    public void Tell(EntityUid uid, string text)
    {
        _popup.PopupEntity(text, uid, uid);
    }

    private string? Refusal(EntityUid uid)
    {
        if (_mobState.IsIncapacitated(uid) || HasComp<SleepingComponent>(uid))
            return "wg-chitinid-refuse-out";

        if (TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0)
            return "wg-chitinid-refuse-cuffed";

        if (_standing.IsDown(uid))
            return "wg-chitinid-refuse-down";

        return _blocker.CanInteract(uid, null) ? null : "wg-chitinid-refuse-now";
    }
}
