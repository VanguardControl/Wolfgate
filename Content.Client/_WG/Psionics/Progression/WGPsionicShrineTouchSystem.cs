using Content.Client.UserInterface.Systems.Actions;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared.CombatMode;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Client._WG.Psionics.Progression;

/// <summary>A click on a shrine asks for its trial and does nothing else, whatever is in the hand.</summary>
public sealed partial class WGPsionicShrineTouchSystem : EntitySystem
{
    [Dependency] private SharedCombatModeSystem _combat = default!;

    public override void Initialize()
    {
        base.Initialize();

        // A handler that returns true keeps the click from the server, which would only refuse it. A power being aimed comes first.
        var touch = new PointerInputCmdHandler(OnUse, outsidePrediction: true);
        var before = new[] { typeof(SharedInteractionSystem) };
        var after = new[] { typeof(ActionUIController) };
        CommandBinds.Builder
            .Bind(new CommandBind(EngineKeyFunctions.Use, touch, before, after))
            .Bind(new CommandBind(ContentKeyFunctions.ActivateItemInWorld, touch, before))
            .Register<WGPsionicShrineTouchSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGPsionicShrineTouchSystem>();
    }

    private bool OnUse(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        if (session?.AttachedEntity is not { } user || !HasComp<WGPsionicShrineComponent>(uid) || _combat.IsInCombatMode(user))
            return false;

        RaiseNetworkEvent(new WGPsionicShrineTouchEvent(GetNetEntity(uid)));
        return true;
    }
}
