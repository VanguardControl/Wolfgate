using Content.Shared.Actions;

namespace Content.Client.UserInterface.Systems.Actions;

/// <summary>Lets the psionic wheel use an action the way its hotbar slot does.</summary>
public sealed partial class ActionUIController
{
    /// <summary>
    /// Uses an action as a click on its hotbar slot would: at once, or by aiming it first. Choosing the one already
    /// being aimed stops aiming.
    /// </summary>
    public void WGPsionicsUse(EntityUid actionId, EntityUid? item = null)
    {
        if (_actionsSystem == null || !_actionsSystem.TryGetActionData(actionId, out var action))
            return;

        // The same predictive request as TryTargetEntityWorld. Never substitute a tile on a miss.
        if (item is { } targetItem && action is EntityWorldTargetActionComponent entityWorld
            && !action.ClientExclusive && SelectingTargetFor == null && action.Enabled
            && action.Charges != 0 && (action.Cooldown == null || action.Cooldown.Value.End <= _timing.CurTime)
            && _playerManager.LocalEntity is { } user
            && EntityManager.TryGetComponent(targetItem, out TransformComponent? transform))
        {
            var coords = transform.Coordinates;
            if (_actionsSystem.ValidateEntityWorldTarget(user, targetItem, coords, (actionId, entityWorld)))
            {
                EntityManager.RaisePredictiveEvent(new RequestPerformActionEvent(EntityManager.GetNetEntity(actionId),
                    EntityManager.GetNetEntity(targetItem), EntityManager.GetNetCoordinates(coords)));
                return;
            }
        }

        if (action is BaseTargetActionComponent target)
            ToggleTargeting(actionId, target);
        else
            _actionsSystem.TriggerAction(actionId, action);
    }
}
