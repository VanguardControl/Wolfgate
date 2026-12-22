using System.Linq;
using Content.Client._WG.ActionLayouts;
using Content.Client.Actions;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Actions.Windows;
using Content.Shared._WG.ActionLayouts;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;

namespace Content.Client.UserInterface.Systems.Actions;

/// <summary>Puts the action bar in the player's saved order for the body, and records the order when they change it.</summary>
public sealed partial class ActionUIController : IOnSystemChanged<WGActionLayoutClientSystem>
{
    [UISystemDependency] private readonly WGActionLayoutClientSystem? _wgLayouts = default;

    /// <summary>The key the bar was last put in order for.</summary>
    private string? _wgOrderedKey;

    /// <summary>The action on the button when the mouse went down on it, and whether that button was on the bar.</summary>
    private (EntityUid? Action, bool OnBar) _wgPress;

    /// <summary>The actions on the bar, in order.</summary>
    public IReadOnlyList<EntityUid?> WgBar => _actions;

    /// <summary>The player's saved order for the current body, or null when there is none.</summary>
    private IReadOnlyList<string>? WgSaved => _wgLayouts?.CurrentKey is { } key ? _wgLayouts.Get(key) : null;

    public void OnSystemLoaded(WGActionLayoutClientSystem system)
    {
        system.OrdersLoaded += WgOnOrdersLoaded;
        system.KeyUpdated += WgOnKeyUpdated;
    }

    public void OnSystemUnloaded(WGActionLayoutClientSystem system)
    {
        system.OrdersLoaded -= WgOnOrdersLoaded;
        system.KeyUpdated -= WgOnKeyUpdated;
    }

    /// <summary>Forgets the saved order for the current body and puts its bar back in the default one.</summary>
    public void WgResetLayout()
    {
        if (_wgLayouts?.CurrentKey is not { } key)
            return;

        _wgLayouts.Reset(key);
        WgReloadBar();
    }

    /// <summary>Records the bar's order for the current body if it differs from <paramref name="before"/>.</summary>
    public void WgBarRearranged(IReadOnlyList<EntityUid?> before)
    {
        if (_wgLayouts?.CurrentKey is not { } key || _actions.SequenceEqual(before))
            return;

        var body = WgBodyActions().Select(a => a.Id).OfType<string>().ToList();
        var bar = WgBarIds().OfType<string>().Take(WGActionLayoutRules.MaxActions).ToList();
        var saved = _wgLayouts.Get(key) ?? new List<string>();
        _wgLayouts.Record(key, WGActionLayoutRules.Merge(saved, bar, body));
        WgUpdateResetButton();
    }

    /// <summary>
    /// Sorts a freshly filled bar into the saved order. Actions it doesn't know keep their order behind the rest, and
    /// ones it knows that a bar isn't filled with by default are added.
    /// </summary>
    private void WgOrderBar()
    {
        _wgOrderedKey = _wgLayouts?.CurrentKey;
        WgUpdateResetButton();
        if (WgSaved is not { } saved)
            return;

        var body = WgBodyActions();
        var places = WGActionLayoutRules.Ranks(body.Select(a => a.Id).ToList(), saved);
        var ranks = new Dictionary<EntityUid, int>();
        for (var i = 0; i < body.Count; i++)
        {
            if (places[i] == WGActionLayoutRules.Unknown)
                continue;

            ranks[body[i].Action] = places[i];
            if (!_actions.Contains(body[i].Action))
                _actions.Add(body[i].Action);
        }

        var ordered = _actions
            .OrderBy(a => a is { } uid ? ranks.GetValueOrDefault(uid, WGActionLayoutRules.Unknown) : WGActionLayoutRules.Unknown)
            .ToList();
        _actions.Clear();
        _actions.AddRange(ordered);
    }

    /// <summary>Whether the saved order has a free place for an action the body gained.</summary>
    private bool WgIsSaved(EntityUid action)
    {
        return WgSaved is { } saved && WGActionLayoutRules.TryGetInsertIndex(WgBarIds(), WgId(action), saved, out _);
    }

    /// <summary>Puts an action the body just gained at its saved place, or at the end. The other buttons keep their order.</summary>
    private void WgAddToBar(EntityUid action)
    {
        if (WgSaved is not { } saved
            || !WGActionLayoutRules.TryGetInsertIndex(WgBarIds(), WgId(action), saved, out var index)
            || index >= _actions.Count)
        {
            _actions.Add(action);
            return;
        }

        // The buttons are filled by index, so they follow at once: input goes by where a button stands.
        _actions.Insert(index, action);
        if (_actionsSystem != null)
            _container?.SetActionData(_actionsSystem, _actions.ToArray());
    }

    /// <summary>Notes which action a mouse press is on, as an action gained before the release can shift the buttons.</summary>
    private void WgNotePress(ActionButton button)
    {
        _wgPress = (button.ActionId, button.Parent is ActionButtonContainer);
    }

    /// <summary>
    /// The action a press on this button is for: the one it had when the mouse went down, or null if the body lost that
    /// action. Without a saved order nothing is inserted between buttons, and it is whatever the button has now.
    /// </summary>
    private EntityUid? WgPressed(ActionButton? button)
    {
        if (button == null || WgSaved == null || _actionsSystem == null)
            return button?.ActionId;

        return _wgPress.Action is { } action && _actionsSystem.GetClientActions().Any(a => a.Id == action) ? action : null;
    }

    /// <summary>The action being dragged, and the bar button it is on now. The button is null for a drag from the actions window.</summary>
    private bool WgTryGetDragged(out EntityUid action, out ActionButton? source)
    {
        action = default;
        source = null;
        if (_menuDragHelper.Dragged is not { } dragged || WgPressed(dragged) is not { } pressed)
            return false;

        action = pressed;
        if (dragged.ActionId == pressed)
        {
            source = dragged.Parent is ActionButtonContainer ? dragged : null;
            return true;
        }

        var index = _actions.IndexOf(pressed);
        if (_wgPress.OnBar && _container != null && index >= 0 && index < _container.ChildCount)
            source = _container[index];

        return true;
    }

    /// <summary>The prototype of each button on the bar, null for one without and for one that stands there a second time.</summary>
    private List<string?> WgBarIds()
    {
        var seen = new HashSet<EntityUid>();
        var ids = new List<string?>();
        foreach (var action in _actions)
        {
            ids.Add(action is { } uid && seen.Add(uid) ? WgId(uid) : null);
        }

        return ids;
    }

    private string? WgId(EntityUid action)
    {
        return EntityManager.GetComponentOrNull<MetaDataComponent>(action)?.EntityPrototype?.ID;
    }

    /// <summary>
    /// The body's actions with their prototype IDs: first those a bar is filled with, then the rest, each in the default
    /// order. Ties go by entity, so two actions of one prototype always come out the same way round.
    /// </summary>
    private List<(EntityUid Action, string? Id)> WgBodyActions()
    {
        if (_actionsSystem == null)
            return new List<(EntityUid, string?)>();

        var actions = _actionsSystem.GetClientActions().ToList();
        actions.Sort((a, b) =>
        {
            if (a.Comp.AutoPopulate != b.Comp.AutoPopulate)
                return a.Comp.AutoPopulate ? -1 : 1;

            var order = ActionsSystem.ActionComparer(a, b);
            return order != 0 ? order : a.Id.CompareTo(b.Id);
        });

        return actions.Select(a => (a.Id, WgId(a.Id))).ToList();
    }

    private void WgOnOrdersLoaded()
    {
        if (_wgLayouts?.CurrentKey != null)
            WgReloadBar();
    }

    private void WgOnKeyUpdated()
    {
        if (_wgLayouts?.CurrentKey != _wgOrderedKey)
            WgReloadBar();
    }

    /// <summary>Fills the bar again from the body's actions.</summary>
    private void WgReloadBar()
    {
        if (_actionsSystem == null)
            return;

        LoadDefaultActions();
        _container?.SetActionData(_actionsSystem, _actions.ToArray());
    }

    /// <summary>Hooks up the reset button of a new actions window.</summary>
    private void WgWatchWindow(ActionsWindow window)
    {
        window.WgResetLayout.Warning = Loc.GetString("wg-action-layout-reset-warning");
        window.WgResetLayout.OnConfirmed += _ => WgResetLayout();
        window.OnOpen += WgUpdateResetButton;
    }

    /// <summary>Shows the reset button on a body that can have actions, usable once there is an order to forget.</summary>
    private void WgUpdateResetButton()
    {
        if (_window is not { Disposed: false } window)
            return;

        var key = _wgLayouts?.CurrentKey;
        window.WgResetLayout.Visible = key != null;
        window.WgResetLayout.Disabled = key == null || _wgLayouts?.Get(key) == null;
    }
}
