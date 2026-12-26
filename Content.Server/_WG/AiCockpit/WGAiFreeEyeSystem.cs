using Content.Server.Physics.Controllers;
using Content.Shared._WG.AiCockpit;
using Content.Shared._WG.Shuttles;
using Content.Shared.Movement.Components;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Configuration;

namespace Content.Server._WG.AiCockpit;

/// <summary>
/// Gives an AI at the helm its view back while it holds a key. Piloting takes the movement relay off the AI, so this puts it
/// back for as long as the key is down. The ship's keys are let go of meanwhile, so it keeps its heading.
/// </summary>
public sealed partial class WGAiFreeEyeSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private MoverController _mover = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGAiFreeEyeEvent>(OnFreeEye);
    }

    private void OnFreeEye(WGAiFreeEyeEvent args, EntitySessionEventArgs session)
    {
        if (session.SenderSession.AttachedEntity is not { } ai)
            return;

        if (!args.Held)
            Pin(ai);
        else if (!Free(ai) && HasComp<StationAiHeldComponent>(ai) && CompOrNull<ShuttleCameraComponent>(ai) is { View: not ShuttleCameraView.Helm })
            _popup.PopupCursor(Loc.GetString("wg-ai-free-eye-camera"), ai, PopupType.MediumCaution);
    }

    /// <summary>Lets an AI's movement keys steer its view again. False if it isn't at a helm, or looks through a camera on the hull.</summary>
    public bool Free(EntityUid ai)
    {
        if (!_cfg.GetCVar(AiCockpitCVars.FreeEye)
            || !HasComp<StationAiHeldComponent>(ai)
            || _stationAi.WGLooksFromCore(ai)
            || CompOrNull<PilotComponent>(ai)?.Console == null
            || CompOrNull<ShuttleCameraComponent>(ai) is { View: not ShuttleCameraView.Helm }
            || !TryComp<PausedPilotingRelayComponent>(ai, out var paused)
            || TerminatingOrDeleted(paused.RelayTarget)
            || !TryComp<InputMoverComponent>(ai, out var mover))
            return false;

        _mover.WgReleaseHeldInput(ai);
        _mover.SetRelay(ai, paused.RelayTarget);

        // The relay asks whether the AI can move, which a pilot can't.
        mover.CanMove = true;
        Dirty(ai, mover);
        return true;
    }

    /// <summary>Pins the view again if the AI is still at the helm. Leaving the helm has given it back for good.</summary>
    public void Pin(EntityUid ai)
    {
        if (!HasComp<StationAiHeldComponent>(ai) || CompOrNull<PilotComponent>(ai)?.Console == null)
            return;

        RemComp<RelayInputMoverComponent>(ai);
        if (!TryComp<InputMoverComponent>(ai, out var mover))
            return;

        mover.CanMove = false;
        Dirty(ai, mover);
    }
}
