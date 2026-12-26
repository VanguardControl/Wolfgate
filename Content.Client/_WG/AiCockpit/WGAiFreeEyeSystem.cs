using Content.Shared._WG.AiCockpit;
using Content.Shared.Shuttles.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Input.Binding;

namespace Content.Client._WG.AiCockpit;

/// <summary>
/// While an AI at the helm holds the free eye key, its movement keys are a walker's again, and the server gives them its view.
/// </summary>
public sealed partial class WGAiFreeEyeSystem : EntitySystem
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;

    private bool _free;

    private bool Piloting => _player.LocalEntity is { } ai
        && HasComp<StationAiHeldComponent>(ai)
        && CompOrNull<PilotComponent>(ai)?.Console != null;

    public override void Initialize()
    {
        base.Initialize();
        _clyde.OnWindowFocused += OnWindowFocused;
        CommandBinds.Builder
            .Bind(WGAiCockpitKeys.WGAiFreeEye, InputCmdHandler.FromDelegate(_ => Hold(), handle: true, outsidePrediction: true))
            .Register<WGAiFreeEyeSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _clyde.OnWindowFocused -= OnWindowFocused;
        CommandBinds.Unregister<WGAiFreeEyeSystem>();
    }

    /// <summary>A key let go in another window never reports its release here.</summary>
    private void OnWindowFocused(WindowFocusedEventArgs args)
    {
        if (!args.Focused)
            Release();
    }

    /// <summary>The key's release isn't heard once the input context has changed, so the key itself is watched.</summary>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_free && (!KeyDown() || !Piloting))
            Release();
    }

    private void Hold()
    {
        if (_free || !Piloting || !_cfg.GetCVar(AiCockpitCVars.FreeEye))
            return;

        _free = true;
        _input.Contexts.SetActiveContext("human");
        RaiseNetworkEvent(new WGAiFreeEyeEvent(true));
    }

    private void Release()
    {
        if (!_free)
            return;

        _free = false;
        if (!Piloting)
            return;

        _input.Contexts.SetActiveContext("shuttle");
        RaiseNetworkEvent(new WGAiFreeEyeEvent(false));
    }

    private bool KeyDown()
    {
        foreach (var binding in _input.GetKeyBindings(WGAiCockpitKeys.WGAiFreeEye))
        {
            if (_input.IsKeyDown(binding.BaseKey))
                return true;
        }

        return false;
    }
}
