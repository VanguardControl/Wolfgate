using System.Numerics;
using Content.Client.Construction;
using Content.Client.Interaction;
using Content.Client.UserInterface.Systems.Actions;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared.Interaction;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Kinesis;

/// <summary>
/// Grip on the client: streams the cursor to the server while the psion holds something, and a click lets it go,
/// flung if it was moving.
/// </summary>
public sealed partial class WGPsionicGripInputSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const float CursorTolerance = 0.1f;

    private Vector2? _lastCursor;

    public override void Initialize()
    {
        base.Initialize();
        CommandBinds.Builder
            .Bind(new CommandBind(EngineKeyFunctions.Use,
                new PointerInputCmdHandler(OnUse, outsidePrediction: true),
                before: new[] { typeof(DragDropSystem), typeof(SharedInteractionSystem), typeof(ConstructionSystem) },
                after: new[] { typeof(ActionUIController) }))
            .Register<WGPsionicGripInputSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGPsionicGripInputSystem>();
    }

    private bool Gripping()
    {
        return _player.LocalEntity is { } player
               && TryComp<WGPsionicGripperComponent>(player, out var gripper)
               && gripper.Held != null;
    }

    private bool OnUse(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (!Gripping() || _ui.GetUIController<ActionUIController>().SelectingTargetFor != null)
            return false;

        RaiseNetworkEvent(new WGPsionicGripReleaseEvent());
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_timing.IsFirstTimePredicted)
            return;

        if (!Gripping())
        {
            _lastCursor = null;
            return;
        }

        if (!_input.MouseScreenPosition.IsValid)
            return;

        var mouse = _eye.PixelToMap(_input.MouseScreenPosition);
        if (mouse.MapId == MapId.Nullspace)
            return;

        if (_lastCursor is { } last && (last - mouse.Position).Length() < CursorTolerance)
            return;

        _lastCursor = mouse.Position;
        RaiseNetworkEvent(new WGPsionicGripCursorEvent { Cursor = GetNetCoordinates(_transform.ToCoordinates(mouse)) });
    }
}
