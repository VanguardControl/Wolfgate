using System.Linq;
using Content.Client._WG.ActionLayouts;
using Content.Client.Actions;
using Content.Client.UserInterface.Systems.Actions.Windows;
using Content.Shared._WG.ActionLayouts;
using Robust.Client.UserInterface.Controllers;

namespace Content.Client.UserInterface.Systems.Actions;

/// <summary>Puts the action bar in the player's saved order for the body, and records the order when they change it.</summary>
public sealed partial class ActionUIController : IOnSystemChanged<WGActionLayoutClientSystem>
{
    [UISystemDependency] private readonly WGActionLayoutClientSystem? _wgLayouts = default;

    /// <summary>The key the bar was last put in order for.</summary>
    private string? _wgOrderedKey;

    /// <summary>The actions on the bar, in order.</summary>
    public IReadOnlyList<EntityUid?> WgBar => _actions;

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

        var body = new Dictionary<EntityUid, string>();
        foreach (var (action, id) in WgBodyActions())
        {
            if (id != null)
                body[action] = id;
        }

        // The same button can stand on the bar twice; only its first place counts.
        var bar = new List<string>();
        foreach (var action in _actions.Distinct())
        {
            if (action is { } uid && body.TryGetValue(uid, out var id) && bar.Count < WGActionLayoutRules.MaxActions)
                bar.Add(id);
        }

        var saved = _wgLayouts.Get(key) ?? new List<string>();
        _wgLayouts.Record(key, WGActionLayoutRules.Merge(saved, bar, body.Values.ToList()));
        WgUpdateResetButton();
    }

    /// <summary>Sorts a freshly filled bar into the saved order. Actions it doesn't know keep their order behind the rest.</summary>
    private void WgOrderBar()
    {
        _wgOrderedKey = _wgLayouts?.CurrentKey;
        WgUpdateResetButton();
        if (WgRanks() is not { } ranks)
            return;

        var ordered = _actions.OrderBy(a => WgRank(ranks, a)).ToList();
        _actions.Clear();
        _actions.AddRange(ordered);
    }

    /// <summary>Puts an action the body just gained at its saved place, or at the end. The other buttons keep their order.</summary>
    private void WgAddToBar(EntityUid action)
    {
        var index = _actions.Count;
        if (WgRanks() is { } ranks && WgRank(ranks, action) is var rank and not WGActionLayoutRules.Unknown)
        {
            var next = _actions.FindIndex(a => WgRank(ranks, a) > rank);
            if (next >= 0)
                index = next;
        }

        _actions.Insert(index, action);
    }

    private static int WgRank(Dictionary<EntityUid, int> ranks, EntityUid? action)
    {
        return action is { } uid ? ranks.GetValueOrDefault(uid, WGActionLayoutRules.Unknown) : WGActionLayoutRules.Unknown;
    }

    /// <summary>The place of each of the body's actions in the saved order, or null when there is no saved order.</summary>
    private Dictionary<EntityUid, int>? WgRanks()
    {
        if (_wgLayouts?.CurrentKey is not { } key || _wgLayouts.Get(key) is not { } saved)
            return null;

        var body = WgBodyActions();
        var ranks = WGActionLayoutRules.Ranks(body.Select(a => a.Id).ToList(), saved);
        var result = new Dictionary<EntityUid, int>();
        for (var i = 0; i < body.Count; i++)
        {
            result[body[i].Action] = ranks[i];
        }

        return result;
    }

    /// <summary>
    /// The body's actions that belong on the bar, with their prototype IDs, in the default order. Ties go by entity, so
    /// two actions of one prototype always come out the same way round.
    /// </summary>
    private List<(EntityUid Action, string? Id)> WgBodyActions()
    {
        if (_actionsSystem == null)
            return new List<(EntityUid, string?)>();

        var actions = _actionsSystem.GetClientActions().Where(a => a.Comp.AutoPopulate).ToList();
        actions.Sort((a, b) =>
        {
            var order = ActionsSystem.ActionComparer(a, b);
            return order != 0 ? order : a.Id.CompareTo(b.Id);
        });

        return actions
            .Select(a => (a.Id, EntityManager.GetComponentOrNull<MetaDataComponent>(a.Id)?.EntityPrototype?.ID))
            .ToList();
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

    /// <summary>Shows the reset button on a body that keeps an order, usable once there is one to forget.</summary>
    private void WgUpdateResetButton()
    {
        if (_window is not { Disposed: false } window)
            return;

        var key = _wgLayouts?.CurrentKey;
        window.WgResetLayout.Visible = key != null;
        window.WgResetLayout.Disabled = key == null || _wgLayouts?.Get(key) == null;
    }
}
