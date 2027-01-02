using Robust.Client.GameObjects;
using Robust.Shared.Input;

namespace Content.Client.ContextMenu.UI;

public sealed partial class EntityMenuUIController
{
    /// <summary>Clicks an entity with the active hand, as a click on its entry in the list does.</summary>
    public void WgClickAsListed(EntityUid entity)
    {
        if (_playerManager.LocalSession is not { } session)
            return;

        var input = _systemManager.GetEntitySystem<InputSystem>();
        var function = EngineKeyFunctions.Use;
        var press = new ClientFullInputCmdMessage(_gameTiming.CurTick, _gameTiming.TickFraction, _inputManager.NetworkBindMap.KeyFunctionID(function))
        {
            State = BoundKeyState.Down,
            Coordinates = _entityManager.GetComponent<TransformComponent>(entity).Coordinates,
            ScreenCoordinates = _inputManager.MouseScreenPosition,
            Uid = entity,
        };
        input.HandleInputCommand(session, function, press);

        // The click on the button is over by now, so nothing else lets go of this one.
        WgRelease(input, session, function, press);
    }
}
