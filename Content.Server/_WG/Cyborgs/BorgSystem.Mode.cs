using System.Linq;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Actions;
using Content.Shared.Hands.Components;
using Content.Shared.PDA;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.UserInterface;

namespace Content.Server.Silicons.Borgs;

public sealed partial class BorgSystem
{
    /// <summary>Whether this cyborg was spawned with the SS13-style cyborg system enabled.</summary>
    public bool WgIsSs13Mode(EntityUid uid)
    {
        return WGBorgMode.IsSs13(EntityManager, uid);
    }

    /// <summary>Prepares the components used by the SS13-style cyborg system.</summary>
    public void WgInitializeSs13Mode(EntityUid chassis)
    {
        if (!WgIsSs13Mode(chassis))
            return;

        EnsureComp<WGBorgRemoteInteractionComponent>(chassis);
        var tray = WgEnsureTray(chassis);
        WgEnsureUpgradeContainer(chassis);

        // The HUD's modular interface button replaces the old Open PDA action.
        if (TryComp<IntrinsicUIComponent>(chassis, out var intrinsic) &&
            intrinsic.UIs.Remove(PdaUiKey.Key, out var pdaEntry))
        {
            if (pdaEntry.ToggleActionEntity is { } action && Exists(action))
                _actions.RemoveAction(chassis, action);
            Dirty(chassis, intrinsic);
        }

        if (!TryComp<BorgChassisComponent>(chassis, out var component) ||
            !TryComp<HandsComponent>(chassis, out var hands))
            return;

        if (component.ModuleContainer != null)
        {
            foreach (var module in component.ModuleContainer.ContainedEntities)
            {
                if (TryComp<SelectableBorgModuleComponent>(module, out var selectable))
                    WgRemoveModuleSwapAction(chassis, selectable);
            }
        }

        if (hands.Hands.Keys.Any(name => !name.StartsWith(WgSlotHandPrefix, StringComparison.Ordinal)))
        {
            var oldFlag = _wgUpdatingTray;
            _wgUpdatingTray = true;
            try
            {
                WgCleanupLegacyHands(chassis, component, hands);
                WgEnsureSlotHands(chassis, component, tray);
            }
            finally
            {
                _wgUpdatingTray = oldFlag;
            }
        }
        else
        {
            WgEnsureSlotHands(chassis, component, tray);
        }

        if (component.SelectedModule is { } selected)
            WgSelectFirstTool(chassis, selected);

        RefreshModuleTray(chassis);
    }

    /// <summary>Detaches and hides a module's stock action-bar swap button for the SS13 HUD.</summary>
    private void WgRemoveModuleSwapAction(EntityUid chassis, SelectableBorgModuleComponent selectable)
    {
        if (selectable.ModuleSwapActionEntity is not { } swapAction ||
            !Exists(swapAction) ||
            !_actions.TryGetActionData(swapAction, out var action))
            return;

        if (action.AutoPopulate)
        {
            action.AutoPopulate = false;
            Dirty(swapAction, action);
        }

        if (action.AttachedEntity == chassis)
            _actions.RemoveAction(chassis, swapAction, action: action);
    }
}
