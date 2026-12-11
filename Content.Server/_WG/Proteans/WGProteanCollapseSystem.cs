using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Sound;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Body.Systems;
using Content.Shared.Chasm;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using StatusEffectsSystem = Content.Shared.StatusEffectNew.StatusEffectsSystem;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Collapse and reform. A Protean that would go critical sheds its body as slurry and waits inside its seed
/// (<see cref="WGProteanDormantComponent"/>) until the seed is fed, or long enough passes, and it rebuilds.
/// </summary>
public sealed partial class WGProteanCollapseSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EmitSoundSystem _emitSound = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private PointLightSystem _lights = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanLookSystem _look = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    /// <summary>Proteans that crossed the threshold this tick. Moving them mid-damage would pull the body out from under it.</summary>
    private readonly HashSet<EntityUid> _collapsing = new();

    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<WGProteanDormantComponent, WGProteanLurchActionEvent>(OnLurch);
        SubscribeLocalEvent<WGProteanDormantComponent, ComponentShutdown>(OnDormantShutdown);
        SubscribeLocalEvent<WGProteanSeedComponent, InteractUsingEvent>(OnSeedInteractUsing);
        SubscribeLocalEvent<WGProteanSeedComponent, ExaminedEvent>(OnSeedExamined);
        SubscribeLocalEvent<WGProteanSeedComponent, EntityTerminatingEvent>(OnSeedTerminating);
    }

    private void OnMobStateChanged(Entity<WGProteanComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState is MobState.Critical or MobState.Dead)
            _collapsing.Add(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_collapsing.Count > 0)
        {
            foreach (var uid in _collapsing.ToArray())
            {
                TryCollapse(uid);
            }

            _collapsing.Clear();
        }

        var now = _timing.CurTime;
        if (now < _nextUpdate)
            return;

        _nextUpdate = now + UpdateInterval;

        // Reforming removes the component being enumerated.
        var ready = new List<Entity<WGProteanDormantComponent>>();
        var query = EntityQueryEnumerator<WGProteanDormantComponent>();
        while (query.MoveNext(out var uid, out var dormant))
        {
            if (HasComp<ActorComponent>(uid))
                dormant.LastSeen = now;

            if (UpdateDormant((uid, dormant), now, PlayerCanReturn(uid)))
                ready.Add((uid, dormant));
        }

        foreach (var ent in ready)
        {
            Reform(ent);
        }
    }

    /// <summary>
    /// Starts rebuilding once there is enough mass; true when the rebuilt body should stand up. Only a seed with a
    /// player who can come back rebuilds by itself, so nobody leaves an empty body standing. Rebuilding by itself
    /// makes no mass: the seed draws in the slurry within <see cref="WGProteanSeedComponent.GatherRange"/> and stands
    /// up with whatever that comes to, thin if it is little.
    /// </summary>
    private bool UpdateDormant(Entity<WGProteanDormantComponent> ent, TimeSpan now, bool hasPlayer)
    {
        if (!TryComp(ent.Comp.Seed, out WGProteanSeedComponent? seed))
            return false;

        if (ent.Comp.ReformAt is { } at)
            return now >= at;

        if (_nanomass.GetMass(ent) < seed.ReformMass)
        {
            var minutes = _cfg.GetCVar(WGProteanCVars.SelfReformMinutes);
            if (!hasPlayer || minutes <= 0f || now < ent.Comp.CollapsedAt + TimeSpan.FromMinutes(minutes))
                return false;

            _nanomass.GatherSlurry(ent.Owner, _transform.GetMapCoordinates(ent.Comp.Seed), seed.GatherRange);
            _popup.PopupEntity(Loc.GetString("wg-protean-self-reform"), ent, ent);
        }

        ent.Comp.ReformAt = now + seed.ReformTime;
        _popup.PopupEntity(Loc.GetString("wg-protean-reform-others"), ent.Comp.Seed, Filter.PvsExcept(ent), true);
        return false;
    }

    /// <summary>Sheds the Protean's body and leaves it dormant inside its seed, where it stood.</summary>
    public bool TryCollapse(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid)
            || HasComp<WGProteanDormantComponent>(uid)
            || !TryComp(uid, out WGNanomassComponent? nanomass)
            || !TryComp(uid, out DamageableComponent? damageable)
            || _nanomass.GetSeed(uid) is not { } battery
            || !TryComp(battery, out WGProteanSeedComponent? seed))
            return false;

        if (HasComp<WGProteanKeptComponent>(uid))
            return CollapseKept((uid, nanomass), damageable, battery);

        var collapsing = new WGProteanCollapsingEvent();
        RaiseLocalEvent(uid, ref collapsing);
        if (TerminatingOrDeleted(uid))
            return false;

        var coords = _transform.GetMoverCoordinates(uid);
        _popup.PopupCoordinates(Loc.GetString("wg-protean-collapse-others", ("name", Identity.Entity(uid, EntityManager))),
            coords, Filter.PvsExcept(uid), true, PopupType.LargeCaution);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(uid):player} collapsed into their seed at {coords:coordinates}");

        var mass = _nanomass.GetMass(uid);
        var now = _timing.CurTime;
        var dormant = new WGProteanDormantComponent
        {
            Seed = battery,
            CollapsedAt = now,
            CollapsedCoords = coords,
            LastSeen = now,
            HadMind = TryComp(uid, out MindContainerComponent? mind) && mind.HasMind,
        };

        // Healed before it turns dormant, which refuses every damage change, so it wakes alive inside the seed.
        _flammable.Extinguish(uid);
        _damageable.SetAllDamage(uid, damageable, 0);
        DropWorn(uid);

        _body.RemoveOrgan(battery);
        _transform.DropNextTo(battery.Owner, uid);
        AddComp(uid, dormant);
        _nanomass.SetMass((uid, nanomass), 0f);
        if (mass > 0f)
            _nanomass.SpillSlurry(coords, nanomass.SlurryPrototype, mass);

        EnterSeed((uid, dormant), (battery.Owner, seed));
        _popup.PopupEntity(Loc.GetString("wg-protean-collapse-self") + "\n" + Loc.GetString("wg-protean-seed-stuck"), uid, uid, PopupType.LargeCaution);
        return true;
    }

    private void EnterSeed(Entity<WGProteanDormantComponent> ent, Entity<WGProteanSeedComponent> seed)
    {
        var container = _container.EnsureContainer<ContainerSlot>(seed, WGProteanSeedComponent.BodyContainer);
        _container.Insert(ent.Owner, container, force: true);

        ent.Comp.Seed = seed;
        _actions.AddAction(ent, ref ent.Comp.LurchAction, seed.Comp.LurchAction);
        Dirty(ent);

        if (TryComp(ent, out WGProteanComponent? protean))
            _lights.SetColor(seed, protean.Accent);
        _lights.SetEnabled(seed, true);
        _emitSound.SetEnabled(seed.Owner, true);
    }

    /// <summary>Clothes and gear have no body to hang on and fall around the seed. Anything that can't come off stays.</summary>
    private void DropWorn(EntityUid uid)
    {
        if (!_inventory.TryGetSlots(uid, out var slots))
            return;

        // Pockets and belts go with the slot they hang from, so dependants come off first.
        foreach (var slot in slots.OrderByDescending(s => s.DependsOn != null))
        {
            _inventory.TryUnequip(uid, slot.Name, silent: true);
        }
    }

    /// <summary>Stands the Protean up where its seed is, in a body that hasn't set yet.</summary>
    public bool Reform(Entity<WGProteanDormantComponent> ent)
    {
        if (HasComp<WGProteanKeptComponent>(ent))
            return ReformKept(ent);

        var seedUid = ent.Comp.Seed;
        if (!TryComp(seedUid, out WGProteanSeedComponent? seed)
            || _body.GetRootPartOrNull(ent) is not { } root)
            return false;

        var coords = _transform.GetMoverCoordinates(seedUid);
        RemComp<WGProteanDormantComponent>(ent);
        if (_container.TryGetContainer(seedUid, WGProteanSeedComponent.BodyContainer, out var container))
            _container.Remove(ent.Owner, container, force: true, destination: coords);
        _body.InsertOrgan(root.Entity, seedUid, WGProteanSeedComponent.OrganSlot);

        _status.TrySetStatusEffectDuration(ent, seed.FreshEffect, seed.FreshTime);
        _look.Shimmer(ent.Owner);
        _popup.PopupEntity(Loc.GetString("wg-protean-reform-self"), ent, ent);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} reformed at {coords:coordinates}");
        return true;
    }

    private void OnDormantShutdown(Entity<WGProteanDormantComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.LurchAction);
        if (TerminatingOrDeleted(ent.Comp.Seed))
            return;

        _lights.SetEnabled(ent.Comp.Seed, false);
        _emitSound.SetEnabled(ent.Comp.Seed, false);
    }

    /// <summary>A seed lying loose rolls a tile toward the target; one in a pocket, hand or locker can't.</summary>
    private void OnLurch(Entity<WGProteanDormantComponent> ent, ref WGProteanLurchActionEvent args)
    {
        if (args.Handled
            || !TryComp(ent.Comp.Seed, out WGProteanSeedComponent? seed)
            || _container.IsEntityInContainer(ent.Comp.Seed))
            return;

        var from = _transform.GetMapCoordinates(ent.Comp.Seed);
        var to = _transform.ToMapCoordinates(args.Target);
        var direction = to.Position - from.Position;
        if (from.MapId != to.MapId || direction.LengthSquared() < 0.01f)
            return;

        args.Handled = true;
        _throwing.TryThrow(ent.Comp.Seed, direction.Normalized() * seed.LurchDistance, seed.LurchSpeed,
            recoil: false, playSound: false);
    }

    /// <summary>Anyone can feed a dormant seed.</summary>
    private void OnSeedInteractUsing(Entity<WGProteanSeedComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled
            || GetOccupant(ent) is not { } occupant
            || !TryComp(occupant, out WGNanomassComponent? nanomass)
            || !_nanomass.Absorbable((occupant.Owner, nanomass), args.Used))
            return;

        args.Handled = true;
        _nanomass.StartAbsorb((occupant.Owner, nanomass), args.Used, args.User, ent);
    }

    /// <summary>How far the seed has got, and whether anyone is still inside it.</summary>
    private void OnSeedExamined(Entity<WGProteanSeedComponent> ent, ref ExaminedEvent args)
    {
        if (GetOccupant(ent) is not { } occupant)
        {
            args.PushMarkup(Loc.GetString("wg-protean-core-examine-empty"));
            return;
        }

        var percent = (int) Math.Clamp(_nanomass.GetMass(occupant) / ent.Comp.ReformMass * 100f, 0f, 100f);
        args.PushMarkup(Loc.GetString("wg-protean-core-examine-dormant"));
        args.PushMarkup(Loc.GetString("wg-protean-core-examine-progress", ("percent", percent)));
        if (PresenceLine(occupant) is { } line)
            args.PushMarkup(line);
    }

    /// <summary>Why the player inside isn't answering, or null when they are there.</summary>
    private string? PresenceLine(Entity<WGProteanDormantComponent> ent)
    {
        if (HasComp<ActorComponent>(ent))
            return null;

        if (!_mind.TryGetMind(ent.Owner, out _, out var mind))
            return Loc.GetString(ent.Comp.HadMind ? "wg-protean-seed-examine-listless" : "wg-protean-core-examine-empty");

        if (mind.IsVisitingEntity)
            return Loc.GetString("wg-protean-seed-examine-adrift");

        var minutes = (int) (_timing.CurTime - ent.Comp.LastSeen).TotalMinutes;
        return Loc.GetString("wg-protean-seed-examine-quiet", ("minutes", minutes));
    }

    /// <summary>Whether a connected player is in the body, or ghosted from it and still able to return.</summary>
    private bool PlayerCanReturn(EntityUid uid)
    {
        if (HasComp<ActorComponent>(uid))
            return true;

        return _mind.TryGetMind(uid, out _, out var mind)
            && mind.VisitingEntity is { } ghost
            && HasComp<ActorComponent>(ghost)
            && TryComp(ghost, out GhostComponent? ghostComp)
            && ghostComp.CanReturnToBody;
    }

    /// <summary>The dormant Protean inside a seed, if there is one.</summary>
    public Entity<WGProteanDormantComponent>? GetOccupant(EntityUid seed)
    {
        if (!_container.TryGetContainer(seed, WGProteanSeedComponent.BodyContainer, out var container))
            return null;

        foreach (var contained in container.ContainedEntities)
        {
            if (TryComp(contained, out WGProteanDormantComponent? dormant))
                return (contained, dormant);
        }

        return null;
    }

    /// <summary>
    /// Something that deletes whatever it touches would take the player along with the seed, so they grow another
    /// one on the spot, keeping the mass they had. A seed that fell down a chasm grows back where the body collapsed.
    /// </summary>
    private void OnSeedTerminating(Entity<WGProteanSeedComponent> ent, ref EntityTerminatingEvent args)
    {
        if (GetOccupant(ent) is not { } occupant
            || TerminatingOrDeleted(occupant)
            || Transform(ent).MapUid is not { } map
            || TerminatingOrDeleted(map)
            || Transform(ent).GridUid is { } grid && TerminatingOrDeleted(grid))
            return;

        var mass = _nanomass.GetMass(occupant);
        var coords = _transform.GetMoverCoordinates(ent);

        // Regrown over a chasm it would fall again forever, so it goes back to where the body collapsed.
        if (HasComp<ChasmFallingComponent>(ent))
        {
            coords = occupant.Comp.CollapsedCoords;
            if (!coords.IsValid(EntityManager) || TerminatingOrDeleted(coords.EntityId))
            {
                _adminLog.Add(LogType.WGProtean, LogImpact.High, $"{ToPrettyString(occupant.Owner):player} was lost with their seed down a chasm at {_transform.GetMoverCoordinates(ent):coordinates}");
                return;
            }
        }

        if (!_container.TryGetContainer(ent, WGProteanSeedComponent.BodyContainer, out var container)
            || !_container.Remove(occupant.Owner, container, force: true, destination: coords))
            return;

        _actions.RemoveAction(occupant.Owner, occupant.Comp.LurchAction);
        occupant.Comp.LurchAction = null;

        var replacement = Spawn(MetaData(ent).EntityPrototype?.ID, coords);
        EnterSeed(occupant, (replacement, EnsureComp<WGProteanSeedComponent>(replacement)));
        _nanomass.SetMass(occupant.Owner, mass);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(occupant.Owner):player} grew a new seed at {coords:coordinates} after theirs was deleted");
    }
}
