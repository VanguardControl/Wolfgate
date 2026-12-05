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
    private bool WgYieldsToFireGroup(BoundKeyFunction hotbar)
    {
        if (!UIManager.GetUIController<WGCockpitUIController>().Active)
            return false;

        var hotbarBinds = _input.GetKeyBindings(hotbar);
        foreach (var group in WGCockpitKeys.WeaponGroups)
        {
            if (!_input.Contexts.ActiveContext.FunctionExistsHierarchy(group))
                continue;

            foreach (var bind in _input.GetKeyBindings(group))
            {
                if (!WgHeld(bind))
                    continue;

                foreach (var own in hotbarBinds)
                {
                    if (own.BaseKey == bind.BaseKey && own.Mod1 == bind.Mod1 && own.Mod2 == bind.Mod2 && own.Mod3 == bind.Mod3)
                        return true;
                }
            }
        }

        return false;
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
