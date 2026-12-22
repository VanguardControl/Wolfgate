using System.Linq;
using Content.Shared._WG.Modsuits.RadialSelector;
using Content.Shared._WG.Proteans;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Wheels that keep a worn Protean's bar short: one for its shots, one for its assists, one for tending its host. The
/// actions in a wheel stay the Protean's, with their own cooldowns and lights, but come off the bar; picking one in the
/// harness's radial menu performs it.
/// </summary>
public sealed partial class WGProteanWheelSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGProteanAbilitiesSystem _abilities = default!;
    [Dependency] private WGProteanHarnessSystem _harness = default!;

    /// <summary>Starts the Fluent key a shot goes by in the menu, which shows an entry's id as its name.</summary>
    private const string ShotName = "wg-protean-shot-name-";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanWearableComponent, WGProteanWornEvent>(OnWorn);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanWheelActionEvent>(OnWheel);
    }

    /// <summary>Takes what a wheel holds off the bar.</summary>
    private void OnWorn(Entity<WGProteanWearableComponent> ent, ref WGProteanWornEvent args)
    {
        if (!TryComp(ent, out WGProteanWornComponent? worn))
            return;

        var held = Wheels(worn).SelectMany(w => w.Event.Actions).ToHashSet();
        foreach (var action in worn.Actions)
        {
            if (Prototype(action)?.ID is { } id && held.Contains(id)
                && _actions.TryGetActionData(action, out var data) && data.AttachedEntity == ent.Owner)
                _actions.RemoveAction(ent, action, action: data);
        }
    }

    private IEnumerable<(EntityUid Action, WGProteanWheelActionEvent Event)> Wheels(WGProteanWornComponent worn)
    {
        foreach (var action in worn.Actions)
        {
            if (TryComp(action, out InstantActionComponent? instant) && instant.Event is WGProteanWheelActionEvent wheel)
                yield return (action, wheel);
        }
    }

    /// <summary>Opens the wheel on the Protean's own harness.</summary>
    private void OnWheel(Entity<WGProteanWornComponent> ent, ref WGProteanWheelActionEvent args)
    {
        if (args.Handled || _harness.GetHarness(ent) is not { } harness)
            return;

        args.Handled = true;
        var entries = new List<RadialSelectorEntry>();
        if (args.Shots)
        {
            foreach (var (shot, projectile) in _abilities.ShotsNow(ent))
            {
                entries.Add(new RadialSelectorEntry { Prototype = ShotKey(shot), Icon = new SpriteSpecifier.EntityPrototype(projectile) });
            }
        }
        else
        {
            foreach (var action in ent.Comp.Actions)
            {
                if (Prototype(action)?.ID is { } id && args.Actions.Contains(id) && _actions.TryGetActionData(action, out var data))
                    entries.Add(new RadialSelectorEntry { Prototype = id, Icon = data.Icon });
            }
        }

        _ui.SetUiState(harness.Owner, RadialSelectorUiKey.Key, new RadialSelectorState(entries, true));
        _ui.OpenUi(harness.Owner, RadialSelectorUiKey.Key, ent);
    }

    private static string ShotKey(WGProteanShot shot)
    {
        return ShotName + shot.ToString().ToLowerInvariant();
    }

    /// <summary>Does what was picked in a wheel; false when the pick was something else the harness's menu lists.</summary>
    public bool TrySelect(EntityUid protean, string picked)
    {
        if (!TryComp(protean, out WGProteanWornComponent? worn))
            return false;

        foreach (var shot in Enum.GetValues<WGProteanShot>())
        {
            if (picked != ShotKey(shot))
                continue;

            if (_blocker.CanConsciouslyPerformAction(protean))
                _abilities.TrySetShot(protean, shot);
            return true;
        }

        // Only what a wheel holds: the rest of the bar can't be worked through the menu.
        if (!Wheels(worn).Any(w => w.Event.Actions.Contains(picked)))
            return false;

        foreach (var action in worn.Actions)
        {
            if (Prototype(action)?.ID != picked || !TryComp(action, out InstantActionComponent? instant))
                continue;

            if (instant.CheckConsciousness && !_blocker.CanConsciouslyPerformAction(protean))
                return true;

            if (!instant.Enabled || instant.Cooldown is { } cooldown && cooldown.End > _timing.CurTime)
                _popup.PopupEntity(Loc.GetString("wg-protean-wheel-wait"), worn.Host, protean);
            else
                _actions.PerformAction(protean, null, action, instant, instant.Event, _timing.CurTime, false);

            return true;
        }

        return false;
    }

    /// <summary>Lights a wheel while something in it is on.</summary>
    public void ShowLit(WGProteanWornComponent worn)
    {
        foreach (var (wheel, held) in Wheels(worn))
        {
            _actions.SetToggled(wheel, worn.Actions.Any(a => Prototype(a)?.ID is { } id && held.Actions.Contains(id)
                                                             && _actions.TryGetActionData(a, out var data) && data.Toggled));
        }
    }
}
