using Content.Server.Storage.Components;
using Content.Server.Storage.EntitySystems;
using Content.Shared._WG.PrisonerBags;
using Content.Shared.ActionBlocker;
using Content.Shared.Atmos;
using Content.Shared.DoAfter;
using Content.Shared.Foldable;
using Content.Shared.Lock;
using Content.Shared.Movement.Events;
using Content.Shared.Popups;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;

namespace Content.Server._WG.PrisonerBags;

/// <summary>Handles prisoner-bag life support, folding, and escape.</summary>
public sealed partial class WGPrisonerBagSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private EntityStorageSystem _storage = default!;
    [Dependency] private LockSystem _lock = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPrisonerBagComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGPrisonerBagComponent, FoldAttemptEvent>(OnFoldAttempt);
        SubscribeLocalEvent<WGPrisonerBagComponent, FoldedEvent>(OnFolded);
        SubscribeLocalEvent<WGPrisonerBagComponent, LockToggleAttemptEvent>(OnLockAttempt);
        SubscribeLocalEvent<WGPrisonerBagComponent, LockToggledEvent>(OnLockToggled);
        SubscribeLocalEvent<WGPrisonerBagComponent, StorageBeforeOpenEvent>(OnBeforeOpen);
        SubscribeLocalEvent<WGPrisonerBagComponent, StorageAfterOpenEvent>(OnAfterOpen);
        SubscribeLocalEvent<WGPrisonerBagComponent, StorageAfterCloseEvent>(OnAfterClose);
        SubscribeLocalEvent<WGPrisonerBagComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<WGPrisonerBagComponent, ContainerRelayMovementEntityEvent>(OnMove);
        SubscribeLocalEvent<WGPrisonerBagComponent, WGPrisonerBagEscapeEvent>(OnEscape);
    }

    private void OnStartup(Entity<WGPrisonerBagComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<EntityStorageComponent>(ent, out var storage) && !storage.Open)
        {
            storage.Airtight = true;
            RefreshAir(storage);
        }

        UpdateAppearance(ent);
    }

    private void OnFoldAttempt(Entity<WGPrisonerBagComponent> ent, ref FoldAttemptEvent args)
    {
        if (TryComp<LockComponent>(ent, out var locked) && locked.Locked)
            args.Cancelled = true;
    }

    private void OnFolded(Entity<WGPrisonerBagComponent> ent, ref FoldedEvent args) => UpdateAppearance(ent);

    private void OnLockAttempt(Entity<WGPrisonerBagComponent> ent, ref LockToggleAttemptEvent args)
    {
        if (TryComp<FoldableComponent>(ent, out var foldable) && foldable.IsFolded ||
            TryComp<EntityStorageComponent>(ent, out var storage) && (storage.Open || storage.Contents.Contains(args.User)))
        {
            if (!args.Silent)
                _popup.PopupEntity(Loc.GetString("wg-prisoner-bag-cannot-cinch"), ent, args.User);
            args.Cancelled = true;
        }
    }

    private void OnLockToggled(Entity<WGPrisonerBagComponent> ent, ref LockToggledEvent args)
    {
        ent.Comp.RestraintVersion++;
        ent.Comp.Resisting = false;
        if (args.Locked && TryComp<EntityStorageComponent>(ent, out var storage))
        {
            foreach (var occupant in storage.Contents.ContainedEntities)
                _popup.PopupEntity(Loc.GetString("wg-prisoner-bag-cinched"), ent, occupant);
        }
        UpdateAppearance(ent);
    }

    private void OnBeforeOpen(Entity<WGPrisonerBagComponent> ent, ref StorageBeforeOpenEvent args)
    {
        if (TryComp<LockComponent>(ent, out var locked) && locked.Locked)
            _lock.Unlock(ent, null, locked);

        if (TryComp<EntityStorageComponent>(ent, out var storage))
        {
            storage.Airtight = false;
            storage.Air.Clear();
        }
    }

    private void OnAfterOpen(Entity<WGPrisonerBagComponent> ent, ref StorageAfterOpenEvent args) => UpdateAppearance(ent);

    private void OnAfterClose(Entity<WGPrisonerBagComponent> ent, ref StorageAfterCloseEvent args)
    {
        if (TryComp<EntityStorageComponent>(ent, out var storage))
        {
            storage.Airtight = true;
            RefreshAir(storage);
        }

        UpdateAppearance(ent);
    }

    private void OnRemoved(Entity<WGPrisonerBagComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != SharedEntityStorageSystem.ContainerName)
            return;

        ent.Comp.RestraintVersion++;
        ent.Comp.Resisting = false;
    }

    private void OnMove(Entity<WGPrisonerBagComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        if (ent.Comp.Resisting || _container.IsEntityInContainer(ent) ||
            !TryComp<LockComponent>(ent, out var locked) || !locked.Locked ||
            !TryComp<EntityStorageComponent>(ent, out var storage) || !storage.Contents.Contains(args.Entity) ||
            !_actionBlocker.CanMove(args.Entity) || !_actionBlocker.CanConsciouslyPerformAction(args.Entity))
            return;

        var after = new DoAfterArgs(EntityManager, args.Entity, ent.Comp.BreakoutTime,
            new WGPrisonerBagEscapeEvent(ent.Comp.RestraintVersion), ent, target: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
            MultiplyDelay = false,
            RequireCanInteract = false,
        };
        if (!_doAfter.TryStartDoAfter(after))
            return;

        ent.Comp.Resisting = true;
        _popup.PopupEntity(Loc.GetString("wg-prisoner-bag-escape-start"), ent, args.Entity);
    }

    private void OnEscape(Entity<WGPrisonerBagComponent> ent, ref WGPrisonerBagEscapeEvent args)
    {
        if (args.Version != ent.Comp.RestraintVersion)
            return;

        ent.Comp.Resisting = false;
        if (args.Cancelled)
        {
            if (TryComp<EntityStorageComponent>(ent, out var cancelledStorage) && cancelledStorage.Contents.Contains(args.User))
                _popup.PopupEntity(Loc.GetString("wg-prisoner-bag-escape-interrupted"), ent, args.User);
            return;
        }

        if (args.Handled ||
            !TryComp<LockComponent>(ent, out var locked) || !locked.Locked ||
            !TryComp<EntityStorageComponent>(ent, out var storage) || storage.Open ||
            !storage.Contents.Contains(args.User) || _container.IsEntityInContainer(ent) ||
            !_actionBlocker.CanMove(args.User) || !_actionBlocker.CanConsciouslyPerformAction(args.User))
            return;

        args.Handled = true;
        _lock.Unlock(ent, null, locked);
        _storage.OpenStorage(ent);
        _popup.PopupEntity(Loc.GetString("wg-prisoner-bag-escape-success"), ent, args.User);
    }

    private void UpdateAppearance(EntityUid uid)
    {
        var state = TryComp<FoldableComponent>(uid, out var fold) && fold.IsFolded
            ? WGPrisonerBagState.Folded
            : TryComp<EntityStorageComponent>(uid, out var storage) && storage.Open
                ? WGPrisonerBagState.Open
                : TryComp<LockComponent>(uid, out var locked) && locked.Locked
                    ? WGPrisonerBagState.Cinched
                    : WGPrisonerBagState.Closed;
        _appearance.SetData(uid, WGPrisonerBagVisuals.State, state);
    }

    private static void RefreshAir(EntityStorageComponent storage)
    {
        var air = storage.Air;
        air.Clear();
        air.Temperature = Atmospherics.T20C;
        var moles = Atmospherics.OneAtmosphere * air.Volume / (Atmospherics.R * air.Temperature);
        air.SetMoles(Gas.Oxygen, moles * 0.21f);
        air.SetMoles(Gas.Nitrogen, moles * 0.79f);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var bags = EntityQueryEnumerator<WGPrisonerBagComponent, EntityStorageComponent>();
        while (bags.MoveNext(out _, out _, out var storage))
        {
            if (!storage.Open)
                RefreshAir(storage);
        }
    }
}
