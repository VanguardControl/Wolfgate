using Content.Client._WG.Cockpit;
using Content.Shared._WG.Cockpit;
using Robust.Client.Input;
using Robust.Shared.Input;

namespace Content.Client.UserInterface.Systems.Actions;

public sealed partial class ActionUIController
{
    /// <summary>
    /// Whether a hotbar key press belongs to a cockpit fire group bound to the same keys, so the hotbar lets it pass.
    /// Both binds sit at the same priority, and which one the engine tries first depends on the saved keybinds.
    /// </summary>
    /// <remarks>
    /// The engine marks the bind it is handling as down before it calls the handler, so the press is that one hotbar
    /// bind. It belongs to the fire group only while the fire group's bind with the same keys is still up, waiting
    /// for this same press; a fire-group key held from an earlier press never takes a different hotbar key.
    /// </remarks>
    private bool WgYieldsToFireGroup(BoundKeyFunction hotbar)
    {
        if (!UIManager.GetUIController<WGCockpitUIController>().Active)
            return false;

        if (WgPressedBind(hotbar) is not { } pressed)
            return false;

        foreach (var group in WGCockpitKeys.WeaponGroups)
        {
            if (!_input.Contexts.ActiveContext.FunctionExistsHierarchy(group))
                continue;

            foreach (var bind in _input.GetKeyBindings(group))
            {
                if (bind.State == BoundKeyState.Up && WgSameKeys(bind, pressed) && WgHeld(bind))
                    return true;
            }
        }

        return false;
    }

    /// <summary>The one bind of the function that is down, or null when none or several are.</summary>
    private IKeyBinding? WgPressedBind(BoundKeyFunction function)
    {
        IKeyBinding? pressed = null;
        foreach (var bind in _input.GetKeyBindings(function))
        {
            if (bind.State != BoundKeyState.Down)
                continue;

            if (pressed != null)
                return null;

            pressed = bind;
        }

        return pressed;
    }

    private static bool WgSameKeys(IKeyBinding a, IKeyBinding b)
    {
        return a.BaseKey == b.BaseKey && a.Mod1 == b.Mod1 && a.Mod2 == b.Mod2 && a.Mod3 == b.Mod3;
    }

    /// <summary>Whether every key of the bind is down.</summary>
    private bool WgHeld(IKeyBinding bind)
    {
        foreach (var key in new[] { bind.BaseKey, bind.Mod1, bind.Mod2, bind.Mod3 })
        {
            if (key != Keyboard.Key.Unknown && !_input.IsKeyDown(key))
                return false;
        }

        return true;
    }
}
