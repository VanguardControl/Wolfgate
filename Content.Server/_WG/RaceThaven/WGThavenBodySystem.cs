using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;

namespace Content.Server._WG.RaceThaven;

/// <summary>What the Thaven abilities ask of a body and its player, and the lines they tell it.</summary>
public sealed partial class WGThavenBodySystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    /// <summary>Whether a body is awake, up, unbound and out in the open. Tells it why not.</summary>
    public bool CanAct(EntityUid uid)
    {
        if (Refusal(uid) is not { } refusal)
            return true;

        Tell(uid, refusal);
        return false;
    }

    /// <summary>A line only the body's own player sees.</summary>
    public void Tell(EntityUid uid, string text, params (string, object)[] args)
    {
        _popup.PopupEntity(Loc.GetString(text, args), uid, uid);
    }

    /// <summary>Who someone is for a promise: their mind, which goes with them into a new body, or else the body.</summary>
    public EntityUid PersonOf(EntityUid uid)
    {
        return _minds.TryGetMind(uid, out var mind, out _) ? mind : uid;
    }

    private string? Refusal(EntityUid uid)
    {
        if (TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0)
            return "wg-thaven-cuffed";

        if (!_mobState.IsAlive(uid) || !_blocker.CanInteract(uid, null) || _standing.IsDown(uid)
            || HasComp<SleepingComponent>(uid) || HasComp<StunnedComponent>(uid) || HasComp<KnockedDownComponent>(uid)
            || HasComp<WolfmedDownedComponent>(uid) || _containers.IsEntityInContainer(uid))
            return "wg-thaven-cant";

        return null;
    }
}
