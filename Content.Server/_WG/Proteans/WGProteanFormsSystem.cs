using System.Linq;
using System.Numerics;
using Content.Server.Polymorph.Components;
using Content.Server.Polymorph.Systems;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.RadialSelector;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Doors.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Mind.Components;
using Content.Shared.Physics;
using Content.Shared.Polymorph;
using Content.Shared.Polymorph.Components;
using Content.Shared.Polymorph.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Stunnable;
using Content.Shared.Tools.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// A Protean's other shapes. The puddle and the animals are polymorphs: the body waits paused, so its upkeep is
/// charged here against its seed. Copying an object is the chameleon projector's disguise, with the Protean as its
/// own projector. Every change costs mass, logs for admins and leaves behind what doesn't fit.
/// </summary>
public sealed partial class WGProteanFormsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private PolymorphSystem _polymorph = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private Robust.Shared.Containers.SharedContainerSystem _container = default!;
    [Dependency] private SharedChameleonProjectorSystem _projector = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WeldableSystem _weldable = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanHarnessSystem _harness = default!;

    private static readonly EntProtoId GatherAction = "ActionWGProteanGather";
    private static readonly EntProtoId SeepAction = "ActionWGProteanSeep";
    private static readonly TimeSpan UpkeepInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextUpkeep;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanFormsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGProteanFormsComponent, WGProteanPuddleActionEvent>(OnPuddleAction);
        SubscribeLocalEvent<WGProteanFormsComponent, WGProteanMimicObjectActionEvent>(OnMimicObject);
        SubscribeLocalEvent<WGProteanFormsComponent, WGProteanMimicAnimalActionEvent>(OnMimicAnimal);
        SubscribeLocalEvent<WGProteanFormComponent, WGProteanGatherActionEvent>(OnGather);
        SubscribeLocalEvent<WGProteanFormComponent, WGProteanSeepActionEvent>(OnSeep);
        SubscribeLocalEvent<WGProteanFormComponent, WGProteanSeepDoAfterEvent>(OnSeeped);
        SubscribeLocalEvent<ChameleonDisguiseComponent, ExaminedEvent>(OnDisguiseExamined);
    }

    private void OnMapInit(Entity<WGProteanFormsComponent> ent, ref MapInitEvent args)
    {
        foreach (var proto in ent.Comp.Actions)
        {
            EntityUid? action = null;
            if (_actions.AddAction(ent, ref action, proto) && action is { } added)
                ent.Comp.ActionEntities.Add(added);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var broken = new List<EntityUid>();
        var mimics = EntityQueryEnumerator<WGProteanMimicComponent>();
        while (mimics.MoveNext(out var uid, out _))
        {
            if (!HasComp<ChameleonDisguisedComponent>(uid))
                broken.Add(uid);
        }

        foreach (var uid in broken)
        {
            Broken(uid);
        }

        if (now < _nextUpkeep)
            return;

        _nextUpkeep = now + UpkeepInterval;
        var thin = new List<Entity<WGProteanFormComponent>>();
        var forms = EntityQueryEnumerator<WGProteanFormComponent>();
        while (forms.MoveNext(out var uid, out var form))
        {
            if (!TryComp(form.Body, out WGNanomassComponent? nanomass))
                continue;

            var upkeep = nanomass.Upkeep * (float) UpkeepInterval.TotalSeconds;
            _nanomass.SpendMass(form.Body, form.Pooled ? upkeep / nanomass.PooledUpkeepDivisor : upkeep);
            if (_nanomass.GetMass(form.Body) < nanomass.ThinThreshold)
                thin.Add((uid, form));
        }

        foreach (var form in thin)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-mass-starving"), form, form, PopupType.MediumCaution);
            Gather(form);
        }
    }

    /// <summary>Why the Protean can't change shape now, or null when it can.</summary>
    private LocId? ChangeRefusal(Entity<WGProteanFormsComponent> ent)
    {
        if (HasComp<WGProteanWornComponent>(ent) || HasComp<WGProteanDormantComponent>(ent))
            return "wg-protean-shift-busy";

        if (_harness.GetHarness(ent) is { } harness
            && (harness.Comp2.State != ModSuitState.Inactive || _modSuit.GetDeployedParts((harness.Owner, harness.Comp2)).Any()))
            return "wg-protean-shift-busy";

        return _nanomass.GetMass(ent) < ent.Comp.ChangeCost ? "wg-protean-not-enough" : null;
    }

    private bool TryPay(Entity<WGProteanFormsComponent> ent)
    {
        if (ChangeRefusal(ent) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return false;
        }

        _nanomass.SpendMass(ent.Owner, ent.Comp.ChangeCost);
        return true;
    }

    /// <summary>Whatever is held, and anything larger than the carry size in the harness, stays where the Protean was.</summary>
    public int LeaveBehind(Entity<WGProteanFormsComponent> ent)
    {
        var count = 0;
        foreach (var held in _hands.EnumerateHeld(ent).ToArray())
        {
            if (_hands.TryDrop(ent.Owner, held, checkActionBlocker: false))
                count++;
        }

        if (_harness.GetHarness(ent) is { } harness && TryComp(harness, out StorageComponent? storage))
        {
            var limit = _items.GetItemSizeWeight(ent.Comp.CarrySize);
            foreach (var item in storage.Container.ContainedEntities.ToArray())
            {
                if (TryComp(item, out ItemComponent? itemComp)
                    && _items.GetItemSizeWeight(itemComp.Size) > limit
                    && _container.Remove(item, storage.Container))
                {
                    _transform.DropNextTo(item, ent.Owner);
                    count++;
                }
            }
        }

        if (count > 0)
            _popup.PopupEntity(Loc.GetString("wg-protean-left-behind", ("count", count)), ent, ent);
        return count;
    }

    private void OnPuddleAction(Entity<WGProteanFormsComponent> ent, ref WGProteanPuddleActionEvent args)
    {
        args.Handled = true;
        TryPuddle(ent);
    }

    /// <summary>Lets go of the body's shape and lies as a puddle of the look the player picked.</summary>
    public EntityUid? TryPuddle(Entity<WGProteanFormsComponent> ent)
    {
        var look = CompOrNull<WGProteanComponent>(ent)?.Puddle ?? WGProteanPuddle.Slime;
        if (!ent.Comp.Puddles.TryGetValue(look, out var polymorph))
            return null;

        var name = Identity.Entity(ent, EntityManager);
        var puddle = Change(ent, polymorph, true);
        if (puddle != null)
            _popup.PopupEntity(Loc.GetString("wg-protean-pool-others", ("name", name)), puddle.Value, Filter.PvsExcept(puddle.Value), true);
        return puddle;
    }

    private EntityUid? Change(Entity<WGProteanFormsComponent> ent, ProtoId<PolymorphPrototype> polymorph, bool pooled)
    {
        if (!TryPay(ent))
            return null;

        LeaveBehind(ent);
        if (_polymorph.PolymorphEntity(ent, polymorph) is not { } shape)
            return null;

        var form = EnsureComp<WGProteanFormComponent>(shape);
        form.Body = ent;
        form.Pooled = pooled;
        foreach (var proto in pooled ? new[] { GatherAction, SeepAction } : new[] { GatherAction })
        {
            EntityUid? action = null;
            if (_actions.AddAction(shape, ref action, proto) && action is { } added)
                form.ActionEntities.Add(added);
        }

        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} became {ToPrettyString(shape):shape}");
        return shape;
    }

    private void OnGather(Entity<WGProteanFormComponent> ent, ref WGProteanGatherActionEvent args)
    {
        args.Handled = true;
        Gather(ent);
    }

    /// <summary>Climbs back into the body.</summary>
    public EntityUid? Gather(Entity<WGProteanFormComponent> ent)
    {
        var at = _transform.GetMoverCoordinates(ent);
        if (_polymorph.Revert(ent.Owner) is not { } body)
            return null;

        _popup.PopupCoordinates(Loc.GetString("wg-protean-cohere-others"), at, Filter.PvsExcept(body), true);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(body):player} gathered back into its body");
        return body;
    }

    /// <summary>Copies an object it can see; never a person.</summary>
    private void OnMimicObject(Entity<WGProteanFormsComponent> ent, ref WGProteanMimicObjectActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out ChameleonProjectorComponent? projector))
            return;

        args.Handled = true;
        if (HasComp<HumanoidAppearanceComponent>(args.Target) || HasComp<MindContainerComponent>(args.Target))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-mimic-person"), ent, ent);
            return;
        }

        if (_projector.IsInvalid(projector, args.Target) || ChangeRefusal(ent) is not null)
        {
            _popup.PopupEntity(Loc.GetString(ChangeRefusal(ent) ?? "wg-protean-mimic-person"), ent, ent);
            return;
        }

        if (!TryPay(ent))
            return;

        LeaveBehind(ent);
        if (!_projector.TryDisguise((ent, projector), ent, args.Target))
            return;

        EnsureComp<WGProteanMimicComponent>(ent);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} copied {ToPrettyString(args.Target):target}");
    }

    /// <summary>A touch or a hit broke the copy: the Protean stands up, staggered.</summary>
    private void Broken(EntityUid uid)
    {
        RemComp<WGProteanMimicComponent>(uid);
        if (!TryComp(uid, out WGProteanFormsComponent? forms))
            return;

        _stun.TryKnockdown(uid, forms.MimicStagger, true);
        _popup.PopupEntity(Loc.GetString("wg-protean-mimic-break-self"), uid, uid, PopupType.MediumCaution);
        _popup.PopupEntity(Loc.GetString("wg-protean-mimic-break-others", ("thing", Loc.GetString("wg-protean-mimic-thing")), ("name", Identity.Entity(uid, EntityManager))),
            uid, Filter.PvsExcept(uid), true);
    }

    /// <summary>Up close, a copied object's surface crawls.</summary>
    private void OnDisguiseExamined(Entity<ChameleonDisguiseComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && HasComp<WGProteanComponent>(ent.Comp.User))
            args.PushMarkup(Loc.GetString("wg-protean-mimic-tell"));
    }

    /// <summary>Opens the animals on the harness's radial menu.</summary>
    private void OnMimicAnimal(Entity<WGProteanFormsComponent> ent, ref WGProteanMimicAnimalActionEvent args)
    {
        if (args.Handled || _harness.GetHarness(ent) is not { } harness)
            return;

        args.Handled = true;
        var entries = ent.Comp.Animals.Keys.Select(mob => new RadialSelectorEntry { Prototype = mob }).ToList();
        _ui.SetUiState(harness.Owner, RadialSelectorUiKey.Key, new RadialSelectorState(entries, true));
        _ui.OpenUi(harness.Owner, RadialSelectorUiKey.Key, ent);
    }

    /// <summary>Takes the picked animal's shape, if it was one of the animals; false when the pick was something else.</summary>
    public bool TrySelectAnimal(EntityUid protean, string picked)
    {
        if (!TryComp(protean, out WGProteanFormsComponent? forms)
            || !forms.Animals.TryGetValue(picked, out var polymorph))
            return false;

        Change((protean, forms), polymorph, false);
        return true;
    }

    /// <summary>Starts threading a puddle under an adjacent door.</summary>
    private void OnSeep(Entity<WGProteanFormComponent> ent, ref WGProteanSeepActionEvent args)
    {
        if (args.Handled || !ent.Comp.Pooled || !HasComp<DoorComponent>(args.Target))
            return;

        args.Handled = true;
        if (SeepRefusal(ent, args.Target, out _) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return;
        }

        var time = (CompOrNull<WGProteanFormsComponent>(ent.Comp.Body)?.SeepTime ?? TimeSpan.FromSeconds(5)) * _nanomass.ShiftSpeed(ent.Comp.Body);
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, time, new WGProteanSeepDoAfterEvent(), ent, target: args.Target)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
            }))
            return;

        _popup.PopupEntity(Loc.GetString("wg-protean-seep-self"), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-protean-seep-near"), ent, Filter.PvsExcept(ent), true);
        if (SeepRefusal(ent, args.Target, out var far) == null)
            _popup.PopupCoordinates(Loc.GetString("wg-protean-seep-far"), far, Filter.Pvs(far, entityMan: EntityManager).RemoveWhereAttachedEntity(e => e == ent.Owner), true);
    }

    /// <summary>Why the puddle can't get under this door, or null with the tile it would come out on.</summary>
    public LocId? SeepRefusal(Entity<WGProteanFormComponent> ent, EntityUid door, out EntityCoordinates far)
    {
        far = default;
        if (_weldable.IsWelded(door))
            return "wg-protean-seep-welded";

        var doorXform = Transform(door);
        if (doorXform.GridUid is not { } grid || !TryComp(grid, out MapGridComponent? gridComp))
            return "wg-protean-seep-blocked";

        var here = _maps.TileIndicesFor(grid, gridComp, Transform(ent).Coordinates);
        var through = _maps.TileIndicesFor(grid, gridComp, doorXform.Coordinates);
        var step = through - here;
        if (Math.Abs(step.X) + Math.Abs(step.Y) != 1)
            return "wg-protean-seep-blocked";

        var target = through + step;
        if (!_maps.TryGetTileRef(grid, gridComp, target, out var tile) || tile.Tile.IsEmpty
            || _turf.IsTileBlocked(grid, target, CollisionGroup.Impassable))
            return "wg-protean-seep-blocked";

        far = _maps.GridTileToLocal(grid, gridComp, target);
        return null;
    }

    private void OnSeeped(Entity<WGProteanFormComponent> ent, ref WGProteanSeepDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } door)
            return;

        args.Handled = true;
        FinishSeep(ent, door);
    }

    /// <summary>Puts the puddle on the far side of the door, which never opens.</summary>
    public bool FinishSeep(Entity<WGProteanFormComponent> ent, EntityUid door)
    {
        if (SeepRefusal(ent, door, out var far) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return false;
        }

        _transform.SetCoordinates(ent, far);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} seeped under {ToPrettyString(door):door}");
        return true;
    }
}
