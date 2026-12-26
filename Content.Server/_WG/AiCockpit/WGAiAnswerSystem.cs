using Content.Server._WG.AiSight;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.AiCockpit;
using Content.Shared._WG.AiCoreCell;
using Content.Shared.Interaction;
using Content.Shared.Lock;
using Content.Shared.Power.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Player;

namespace Content.Server._WG.AiCockpit;

/// <summary>Works out why an AI's click does nothing, and tells its player.</summary>
public sealed partial class WGAiAnswerSystem : SharedWGAiAnswerSystem
{
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private WGAiSightSystem _sight = default!;

    protected override void Answer(EntityUid ai, EntityUid target)
    {
        if (TryComp<ActorComponent>(ai, out var actor) && WhyNot(ai, target) is { } reason)
            RaiseNetworkEvent(new WGAiRefusalEvent(GetNetEntity(target), reason), actor.PlayerSession);
    }

    /// <summary>
    /// Why a click of an AI on something does nothing, or null if it does something, or if the AI sleeps or isn't to know that
    /// the thing is there.
    /// </summary>
    public WGAiRefusal? WhyNot(EntityUid ai, EntityUid target)
    {
        if (TerminatingOrDeleted(target) || HasComp<WGAiAsleepComponent>(ai) || _sight.IsKeptFrom(ai, target))
            return null;

        // An AI that looks out of its core works nothing, whatever it clicks.
        if (StationAi.WGTryGetCore(ai, out var core) && StationAi.WGLooksFromCore(ai))
            return StationAi.WGIsLoose(core.Owner) ? WGAiRefusal.CoreLoose : WGAiRefusal.NoPower;

        // A door beside a watched crewmate opens its menu on another ship too.
        if (!StationAi.WGDoorInReach(ai, target))
            return WGAiRefusal.OtherShip;

        if (!TryComp<StationAiWhitelistComponent>(target, out var machine))
            return WGAiRefusal.NeedsHands;

        if (!machine.Enabled)
            return WGAiRefusal.WireCut;

        if (!StationAi.WGCanAct(ai))
            return WGAiRefusal.CoreLoose;

        var powered = _power.IsPowered(target);
        if (!_interaction.InRangeAndAccessible(ai, target))
            return powered || machine.WGNeedsCamera ? WGAiRefusal.NoCamera : WGAiRefusal.NoPower;

        if (!powered && HasComp<ActivatableUIRequiresPowerComponent>(target))
            return WGAiRefusal.NoPower;

        // The helm has a line of its own.
        return HasComp<ActivatableUIRequiresLockComponent>(target) && TryComp<LockComponent>(target, out var bolt) && bolt.Locked
            ? WGAiRefusal.Locked
            : null;
    }
}
