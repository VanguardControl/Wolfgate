using System.Linq;
using Content.Server.Storage.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Alert;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Folding down: a Protean becomes its seed by choice, to be carried about. It goes the way a collapse does, but keeps its
/// mass and its hurts, stays awake, can whisper, has no clock and stands up when it likes.
/// </summary>
public sealed partial class WGProteanFoldSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanCollapseSystem _collapse = default!;
    [Dependency] private WGProteanSeatSystem _seats = default!;
    [Dependency] private WGProteanWorkSystem _work = default!;

    /// <summary>When a folded seed's rebuild is due, which is never: it holds off a collapsed one's clocks.</summary>
    private static readonly TimeSpan NoClock = TimeSpan.FromDays(3650);

    public override void Initialize()
    {
        base.Initialize();

        // Its alert goes up after the collapse system has put up a collapsed seed's.
        UpdatesAfter.Add(typeof(WGProteanCollapseSystem));

        SubscribeLocalEvent<WGProteanWorkComponent, WGProteanFoldActionEvent>(OnFold);
        SubscribeLocalEvent<WGProteanWorkComponent, WGProteanFoldDoAfterEvent>(OnFolded);
        SubscribeLocalEvent<WGProteanFoldedComponent, WGProteanUnfoldActionEvent>(OnUnfold);
        SubscribeLocalEvent<WGProteanFoldedComponent, WGProteanUnfoldDoAfterEvent>(OnUnfolded);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var stood = new List<Entity<WGProteanFoldedComponent>>();
        var query = EntityQueryEnumerator<WGProteanFoldedComponent>();
        while (query.MoveNext(out var uid, out var folded))
        {
            if (!TryComp(uid, out WGProteanDormantComponent? dormant))
            {
                // Stood up some other way, such as by staff.
                stood.Add((uid, folded));
                continue;
            }

            _alerts.ClearAlert(uid, dormant.Alert);
            _alerts.ShowAlert(uid, folded.Alert);
        }

        foreach (var ent in stood)
        {
            Finish(ent);
        }
    }

    private void OnFold(Entity<WGProteanWorkComponent> ent, ref WGProteanFoldActionEvent args)
    {
        if (args.Handled || !CanFold(ent))
            return;

        args.Handled = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.FoldTime, new WGProteanFoldDoAfterEvent(), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DuplicateCondition = DuplicateConditions.SameEvent,
        });
        if (args.Handled)
            _popup.PopupEntity(Loc.GetString("wg-protean-fold-start", ("name", Identity.Entity(ent, EntityManager))), ent, Filter.PvsExcept(ent), true);
    }

    /// <summary>Whether it can fold down now, telling it why not. Cuffs hold it: this is no way out of them.</summary>
    private bool CanFold(Entity<WGProteanWorkComponent> ent)
    {
        LocId? refusal = HasComp<WGProteanWornComponent>(ent) ? "wg-protean-shift-worn"
            : HasComp<WGProteanHostComponent>(ent) ? "wg-protean-stack-carrying"
            : TryComp(ent, out WGProteanPetsComponent? pets) && pets.Pet is { } pet && !TerminatingOrDeleted(pet) ? "wg-protean-fold-pet"
            : TryComp(ent, out CuffableComponent? cuffable) && _cuffs.IsCuffed((ent, cuffable)) ? "wg-protean-work-held"
            : _nanomass.GetMass(ent) < ent.Comp.FoldMinimum ? "wg-protean-fold-thin"
            : null;
        if (refusal is { } line)
        {
            _seats.Tell(ent, Loc.GetString(line));
            return false;
        }

        return _work.TryBody(ent, out _);
    }

    private void OnFolded(Entity<WGProteanWorkComponent> ent, ref WGProteanFoldDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !CanFold(ent))
            return;

        args.Handled = true;
        TryFold(ent);
    }

    /// <summary>Folds down now, whatever the Protean's mass.</summary>
    public bool TryFold(Entity<WGProteanWorkComponent> ent)
    {
        if (HasComp<WGProteanFoldedComponent>(ent) || !TryComp(ent, out DamageableComponent? damageable))
            return false;

        var folded = new WGProteanFoldedComponent { Damage = new DamageSpecifier(damageable.Damage) };
        if (!EnterSeed(ent) || !TryComp(ent, out WGProteanDormantComponent? dormant))
            return false;

        AddComp(ent.Owner, folded);
        dormant.ReformAt = _timing.CurTime + NoClock;
        _actions.AddAction(ent, ref folded.UnfoldAction, ent.Comp.UnfoldAction);
        _popup.PopupEntity(Loc.GetString("wg-protean-fold-self"), ent, ent, PopupType.Medium);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} folded down into their seed by choice");
        return true;
    }

    /// <summary>
    /// The one place this calls a collapse. The mass is taken out of the seed first, so the collapse has none to spill, and
    /// put back after. What a voluntary collapse should skip (its popups, the respawn timer) goes here.
    /// </summary>
    private bool EnterSeed(EntityUid protean)
    {
        var mass = _nanomass.GetMass(protean);
        _nanomass.Drain(protean);
        var entered = _collapse.TryCollapse(protean);
        _nanomass.SetMass(protean, mass);
        return entered;
    }

    private void OnUnfold(Entity<WGProteanFoldedComponent> ent, ref WGProteanUnfoldActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out WGProteanWorkComponent? work) || !CanStand(ent))
            return;

        // Its seed may be in a moving pocket, and nothing it can't do in there matters to standing up.
        args.Handled = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, work.UnfoldTime, new WGProteanUnfoldDoAfterEvent(), ent)
        {
            RequireCanInteract = false,
            DuplicateCondition = DuplicateConditions.SameEvent,
        });
        if (args.Handled && TryComp(ent, out WGProteanDormantComponent? dormant))
            _popup.PopupEntity(Loc.GetString("wg-protean-reform-others"), dormant.Seed, Filter.PvsExcept(ent), true);
    }

    private void OnUnfolded(Entity<WGProteanFoldedComponent> ent, ref WGProteanUnfoldDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !CanStand(ent))
            return;

        args.Handled = true;
        TryUnfold(ent);
    }

    /// <summary>A pocket, a bag or a hand lets it out. A locker or a crate has to be opened first.</summary>
    private bool CanStand(EntityUid protean)
    {
        if (!TryComp(protean, out WGProteanDormantComponent? dormant))
            return false;

        if (!_container.GetContainingContainers(dormant.Seed).Any(holder => HasComp<EntityStorageComponent>(holder.Owner)))
            return true;

        _popup.PopupEntity(Loc.GetString("wg-protean-fold-shut"), protean, protean);
        return false;
    }

    /// <summary>Stands up now, for <see cref="WGProteanWorkComponent.UnfoldCost"/>, as hurt as it was.</summary>
    public bool TryUnfold(Entity<WGProteanFoldedComponent> ent)
    {
        if (!TryComp(ent, out WGProteanDormantComponent? dormant) || !_collapse.Reform((ent, dormant)))
            return false;

        Finish(ent);
        if (TryComp(ent, out WGProteanWorkComponent? work))
            _nanomass.SpendMass(ent.Owner, work.UnfoldCost);
        return true;
    }

    private void Finish(Entity<WGProteanFoldedComponent> ent)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.UnfoldAction);
        _alerts.ClearAlert(ent, ent.Comp.Alert);
        var damage = ent.Comp.Damage;
        RemComp<WGProteanFoldedComponent>(ent);
        if (TryComp(ent, out DamageableComponent? damageable))
            _damageable.SetDamage(ent, damageable, damage);
    }
}
