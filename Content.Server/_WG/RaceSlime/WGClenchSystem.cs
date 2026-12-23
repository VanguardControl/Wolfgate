using System.Linq;
using Content.Shared._WG.RaceSlime;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Localizations;
using Content.Shared.Mobs;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceSlime;

/// <summary>
/// Clenching: a slime firms its body up, and anyone else has to work for a few seconds to open it. What it carries can
/// be seen from up close whether it is firm or soft.
/// </summary>
public sealed partial class WGClenchSystem : EntitySystem
{
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGSlimeReadySystem _ready = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGFirmBodyComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGFirmBodyComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGFirmBodyComponent, WGFirmUpActionEvent>(OnAction);
        SubscribeLocalEvent<WGFirmBodyComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGFirmBodyComponent, SleepStateChangedEvent>(OnSleepState);
        SubscribeLocalEvent<WGFirmBodyComponent, CuffedStateChangeEvent>(OnCuffState);
        SubscribeLocalEvent<WGFirmBodyComponent, WGReachBlockedEvent>(OnReachBlocked);
        SubscribeLocalEvent<WGFirmBodyComponent, WGReachInsideDoAfterEvent>(OnReachedInside);
        SubscribeLocalEvent<WGFirmBodyComponent, BoundUIClosedEvent>(OnWindowClosed);
        SubscribeLocalEvent<WGFirmBodyComponent, ExaminedEvent>(OnExamined);
    }

    private void OnMapInit(Entity<WGFirmBodyComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGFirmBodyComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    private void OnAction(Entity<WGFirmBodyComponent> ent, ref WGFirmUpActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TrySetFirm(ent, !ent.Comp.Firm);
    }

    /// <summary>Firms the body up or lets it go soft at its owner's wish, or says why not.</summary>
    public bool TrySetFirm(Entity<WGFirmBodyComponent> ent, bool firm)
    {
        if (_ready.Refuses(ent))
            return false;

        SetFirm(ent, firm);
        _ready.Tell(ent, firm ? "wg-slime-firm-on" : "wg-slime-firm-off");
        return true;
    }

    private void SetFirm(Entity<WGFirmBodyComponent> ent, bool firm)
    {
        if (ent.Comp.Firm == firm)
            return;

        ent.Comp.Firm = firm;
        ent.Comp.Reached.Clear();
        Dirty(ent);

        if (firm)
        {
            // A hand that is in already stays in, so firming up doesn't throw out a search.
            _ui.CloseUi(ent.Owner, StorageComponent.StorageUiKey.Key, ent.Owner);
            ent.Comp.Reached.UnionWith(_ui.GetActors(ent.Owner, StorageComponent.StorageUiKey.Key));
        }

        _actions.SetToggled(ent.Comp.ActionEntity, firm);
        _speed.RefreshMovementSpeedModifiers(ent);
    }

    /// <summary>Lets go when the body no longer can hold itself firm.</summary>
    private void CheckGrip(Entity<WGFirmBodyComponent> ent)
    {
        if (ent.Comp.Firm && !TerminatingOrDeleted(ent) && !_ready.CanAct(ent))
            SetFirm(ent, false);
    }

    private void OnMobState(Entity<WGFirmBodyComponent> ent, ref MobStateChangedEvent args) => CheckGrip(ent);

    private void OnSleepState(Entity<WGFirmBodyComponent> ent, ref SleepStateChangedEvent args) => CheckGrip(ent);

    private void OnCuffState(Entity<WGFirmBodyComponent> ent, ref CuffedStateChangeEvent args) => CheckGrip(ent);

    private void OnReachBlocked(Entity<WGFirmBodyComponent> ent, ref WGReachBlockedEvent args)
    {
        if (args.Actor == ent.Owner)
        {
            _ready.Tell(ent, "wg-slime-firm-self");
            return;
        }

        var doAfter = new DoAfterArgs(EntityManager, args.Actor, ent.Comp.ReachTime, new WGReachInsideDoAfterEvent(), ent, target: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        };
        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        _popup.PopupEntity(Loc.GetString("wg-slime-firm-reach-start", ("target", Identity.Entity(ent, EntityManager))), ent, args.Actor);
        _popup.PopupEntity(Loc.GetString("wg-slime-firm-reach-felt", ("user", Identity.Entity(args.Actor, EntityManager))),
            ent, ent, PopupType.LargeCaution);
    }

    private void OnReachedInside(Entity<WGFirmBodyComponent> ent, ref WGReachInsideDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        ent.Comp.Reached.Add(args.User);
        _storage.OpenStorageUI(ent, args.User, silent: false);
        if (!_ui.IsUiOpen(ent.Owner, StorageComponent.StorageUiKey.Key, args.User))
        {
            ent.Comp.Reached.Remove(args.User);
            return;
        }

        _adminLog.Add(LogType.Storage, LogImpact.Low,
            $"{ToPrettyString(args.User):user} worked a hand into the firm body of {ToPrettyString(ent):target}");
    }

    private void OnWindowClosed(Entity<WGFirmBodyComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.UiKey is StorageComponent.StorageUiKey.Key)
            ent.Comp.Reached.Remove(args.Actor);
    }

    private void OnExamined(Entity<WGFirmBodyComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var target = ("target", (object) Identity.Entity(ent, EntityManager));
        if (TryComp<StorageComponent>(ent, out var storage) && storage.Container.ContainedEntities.Count > 0)
        {
            var items = storage.Container.ContainedEntities
                .Select(item => FormattedMessage.EscapeText(Identity.Name(item, EntityManager)))
                .ToList();
            args.PushMarkup(Loc.GetString("wg-slime-belly-examine", target, ("items", ContentLocalizationManager.FormatList(items))));
        }

        if (ent.Comp.Firm)
            args.PushMarkup(Loc.GetString("wg-slime-firm-examine", target));
    }
}
