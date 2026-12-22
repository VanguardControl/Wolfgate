using System.Linq;
using Content.Server._Corvax.Respawn;
using Content.Server._WG.MappingMode;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Ghost;
using Content.Server.Sound;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Alert;
using Content.Shared.Body.Systems;
using Content.Shared.Chasm;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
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
using Robust.Shared.Prototypes;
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
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EmitSoundSystem _emitSound = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private GhostSystem _ghost = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private PointLightSystem _lights = default!;
    [Dependency] private RespawnSystem _respawn = default!;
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
    [Dependency] private WGProteanSoundSystem _sounds = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    /// <summary>Proteans that crossed the threshold this tick. Moving them mid-damage would pull the body out from under it.</summary>
    private readonly HashSet<EntityUid> _collapsing = new();

    private TimeSpan _nextUpdate;
    private TimeSpan _lastUpdate;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<WGProteanComponent, PlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<WGProteanDormantComponent, WGProteanLurchActionEvent>(OnLurch);
        SubscribeLocalEvent<WGProteanDormantComponent, ComponentShutdown>(OnDormantShutdown);
        SubscribeLocalEvent<WGProteanSeedComponent, InteractUsingEvent>(OnSeedInteractUsing);
        SubscribeLocalEvent<WGProteanSeedComponent, ExaminedEvent>(OnSeedExamined);
        SubscribeLocalEvent<WGProteanSeedComponent, EntityTerminatingEvent>(OnSeedTerminating);
        SubscribeLocalEvent<GhostAttemptHandleEvent>(OnGhostAttempt, after: new[] { typeof(WGMappingModeSystem) });
    }

    private void OnMobStateChanged(Entity<WGProteanComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState is MobState.Critical or MobState.Dead)
            _collapsing.Add(ent);
    }

    /// <summary>A player who was a ghost when their body stood up is off the respawn wait once they are back in it.</summary>
    private void OnAttached(Entity<WGProteanComponent> ent, ref PlayerAttachedEvent args)
    {
        if (!HasComp<WGProteanDormantComponent>(ent))
            _respawn.WGStoodUp(ent);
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
        var elapsed = now - _lastUpdate;
        _lastUpdate = now;

        // Reforming removes the component being enumerated.
        var ready = new List<Entity<WGProteanDormantComponent>>();
        var query = EntityQueryEnumerator<WGProteanDormantComponent>();
        while (query.MoveNext(out var uid, out var dormant))
        {
            if (HasComp<ActorComponent>(uid))
                dormant.LastSeen = now;

            // One that folded down by choice has no clock and nothing to wait for.
            if (HasComp<WGProteanFoldedComponent>(uid))
                continue;

            if (UpdateDormant((uid, dormant), now, elapsed, PlayerCanReturn(uid)))
                ready.Add((uid, dormant));
            else
                ShowWait((uid, dormant));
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
    /// up with whatever that comes to, thin if it is little. Until then a loose one sips at that slurry, which can be
    /// enough, and one someone holds has its clock stopped.
    /// </summary>
    private bool UpdateDormant(Entity<WGProteanDormantComponent> ent, TimeSpan now, TimeSpan elapsed, bool hasPlayer)
    {
        if (!TryComp(ent.Comp.Seed, out WGProteanSeedComponent? seed))
            return false;

        if (ent.Comp.ReformAt is { } at)
            return now >= at;

        var minutes = _cfg.GetCVar(WGProteanCVars.SelfReformMinutes);
        if (_container.IsEntityInContainer(ent.Comp.Seed))
            HoldClock(ent, now, elapsed);
        else if (hasPlayer && minutes > 0f)
            _nanomass.DrawSlurry(ent, _transform.GetMapCoordinates(ent.Comp.Seed), seed.GatherRange,
                MathF.Min(seed.DrawRate * (float) elapsed.TotalSeconds, seed.ReformMass - _nanomass.GetMass(ent)));

        var line = Loc.GetString("wg-protean-reform-start", ("seconds", (int) seed.ReformTime.TotalSeconds));
        if (_nanomass.GetMass(ent) < seed.ReformMass)
        {
            if (!hasPlayer || minutes <= 0f || now < ent.Comp.CollapsedAt + ent.Comp.HeldFor + TimeSpan.FromMinutes(minutes))
                return false;

            _nanomass.GatherSlurry(ent.Owner, _transform.GetMapCoordinates(ent.Comp.Seed), seed.GatherRange);
            line = Loc.GetString("wg-protean-self-reform") + "\n" + line;
        }

        if (Shortfall(seed, _nanomass.GetMass(ent)) > 0f)
            line += "\n" + Loc.GetString("wg-protean-reform-more");

        ent.Comp.ReformAt = now + seed.ReformTime;
        var player = PlayerEntity(ent) ?? ent.Owner;
        _popup.PopupEntity(line, player, player);
        _popup.PopupEntity(Loc.GetString("wg-protean-reform-others"), ent.Comp.Seed,
            Filter.Pvs(ent.Comp.Seed).RemoveWhereAttachedEntity(e => e == player), true);
        _sounds.Play(ent.Comp.Seed, WGProteanSound.Rebuild);
        return false;
    }

    /// <summary>
    /// Puts off rebuilding by itself while the seed is inside something, up to <see cref="WGProteanHeldComponent.Limit"/>
    /// within any <see cref="WGProteanHeldComponent.Window"/>, however many collapses that takes in.
    /// </summary>
    private void HoldClock(Entity<WGProteanDormantComponent> ent, TimeSpan now, TimeSpan elapsed)
    {
        var past = EnsureComp<WGProteanHeldComponent>(ent);
        var since = now - past.Window;
        past.Stretches.RemoveAll(s => s.End <= since);

        var held = past.Limit;
        foreach (var (start, end) in past.Stretches)
        {
            held -= end - (start > since ? start : since);
        }

        if (held > elapsed)
            held = elapsed;
        if (held <= TimeSpan.Zero)
            return;

        ent.Comp.HeldFor += held;
        if (past.Stretches.Count > 0 && past.Stretches[^1] is var last && last.End >= now - elapsed)
            past.Stretches[^1] = (last.Start, last.End + held);
        else
            past.Stretches.Add((now - held, now));
    }

    /// <summary>How hurt a body rebuilt from this much mass stands up.</summary>
    private static float Shortfall(WGProteanSeedComponent seed, float mass)
    {
        return seed.ReformDamage * Math.Clamp((seed.WholeMass - mass) / MathF.Max(seed.WholeMass - seed.ReformMass, 1f), 0f, 1f);
    }

    /// <summary>The player's alert: mass against what the seed needs, and a clock to gathering itself, then to standing up.</summary>
    private void ShowWait(Entity<WGProteanDormantComponent> ent)
    {
        if (!TryComp(ent.Comp.Seed, out WGProteanSeedComponent? seed))
            return;

        (TimeSpan, TimeSpan)? clock = null;
        var minutes = _cfg.GetCVar(WGProteanCVars.SelfReformMinutes);
        if (ent.Comp.ReformAt is { } at)
            clock = (at - seed.ReformTime, at);
        else if (minutes > 0f)
        {
            // Both ends move while it is held, so the clock stands still.
            var from = ent.Comp.CollapsedAt + ent.Comp.HeldFor;
            clock = (from, from + TimeSpan.FromMinutes(minutes));
        }

        var level = (short) Math.Clamp(_nanomass.GetMass(ent) / seed.ReformMass * 10f, 0f, 10f);
        _alerts.ShowAlert(ent, ent.Comp.Alert, level, clock);
    }

    /// <summary>
    /// Sheds the Protean's body and leaves it dormant inside its seed, where it stood. Its player then waits to respawn
    /// as after a death. One that went down by choice (<paramref name="voluntary"/>) doesn't, and whoever asked does the telling.
    /// </summary>
    public bool TryCollapse(EntityUid uid, bool voluntary = false)
    {
        if (TerminatingOrDeleted(uid)
            || HasComp<WGProteanDormantComponent>(uid)
            || !TryComp(uid, out WGNanomassComponent? nanomass)
            || !TryComp(uid, out DamageableComponent? damageable)
            || _nanomass.GetSeed(uid) is not { } battery
            || !TryComp(battery, out WGProteanSeedComponent? seed))
            return false;

        if (HasComp<WGProteanBondedComponent>(uid))
            return CollapseBonded((uid, nanomass), damageable, battery);

        var collapsing = new WGProteanCollapsingEvent();
        RaiseLocalEvent(uid, ref collapsing);
        if (TerminatingOrDeleted(uid))
            return false;

        var coords = _transform.GetMoverCoordinates(uid);
        _sounds.Play(coords, WGProteanSound.Collapse);
        if (!voluntary)
        {
            _popup.PopupCoordinates(Loc.GetString("wg-protean-collapse-others", ("name", Identity.Entity(uid, EntityManager))),
                coords, Filter.PvsExcept(uid), true, PopupType.LargeCaution);
            _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(uid):player} collapsed into their seed at {coords:coordinates}");
        }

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
        if (voluntary)
            return true;

        _respawn.WGCollapsed(uid);
        _popup.PopupEntity(Loc.GetString("wg-protean-collapse-self") + "\n" + WaitLine(), uid, uid, PopupType.LargeCaution);
        ShowWait((uid, dormant));
        return true;
    }

    /// <summary>What can bring a collapsed Protean back, and how long it takes if nobody does.</summary>
    private string WaitLine()
    {
        var minutes = _cfg.GetCVar(WGProteanCVars.SelfReformMinutes);
        return minutes > 0f
            ? Loc.GetString("wg-protean-seed-stuck", ("minutes", (int) MathF.Ceiling(minutes)))
            : Loc.GetString("wg-protean-seed-stuck-fed-only");
    }

    private void EnterSeed(Entity<WGProteanDormantComponent> ent, Entity<WGProteanSeedComponent> seed)
    {
        var container = _container.EnsureContainer<ContainerSlot>(seed, WGProteanSeedComponent.BodyContainer);
        _container.Insert(ent.Owner, container, force: true);

        ent.Comp.Seed = seed;
        _actions.AddAction(ent, ref ent.Comp.LurchAction, seed.Comp.LurchAction);
        Dirty(ent);

        _look.Paint(seed, ent);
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

    /// <summary>
    /// Stands the Protean up where its seed is, in a body that hasn't set yet and is as hurt as it was short of mass.
    /// </summary>
    public bool Reform(Entity<WGProteanDormantComponent> ent)
    {
        if (HasComp<WGProteanBondedComponent>(ent))
            return ReformBonded(ent);

        var seedUid = ent.Comp.Seed;
        if (!TryComp(seedUid, out WGProteanSeedComponent? seed)
            || _body.GetRootPartOrNull(ent) is not { } root)
            return false;

        var coords = _transform.GetMoverCoordinates(seedUid);
        // One that folded down by choice is as hurt as it was, which the fold system sees to.
        var hurt = HasComp<WGProteanFoldedComponent>(ent) ? 0f : Shortfall(seed, _nanomass.GetMass(ent));
        RemComp<WGProteanDormantComponent>(ent);
        if (_container.TryGetContainer(seedUid, WGProteanSeedComponent.BodyContainer, out var container))
            _container.Remove(ent.Owner, container, force: true, destination: coords);
        _body.InsertOrgan(root.Entity, seedUid, WGProteanSeedComponent.OrganSlot);

        // Set, not dealt, so it sheds no slurry and doesn't put off healing.
        if (hurt > 0f && TryComp(ent, out DamageableComponent? damageable))
        {
            var damage = new DamageSpecifier(damageable.Damage);
            damage.DamageDict[Blunt] = FixedPoint2.New(hurt);
            _damageable.SetDamage(ent, damageable, damage);
        }

        _respawn.WGStoodUp(ent);
        _status.TrySetStatusEffectDuration(ent, seed.FreshEffect, seed.FreshTime);
        _look.Shimmer(ent.Owner);
        var player = PlayerEntity(ent) ?? ent.Owner;
        _popup.PopupEntity(Loc.GetString(hurt > 0f ? "wg-protean-reform-self-hurt" : "wg-protean-reform-self"), player, player);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} reformed at {coords:coordinates}");
        return true;
    }

    private void OnDormantShutdown(Entity<WGProteanDormantComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
        {
            _actions.RemoveAction(ent.Owner, ent.Comp.LurchAction);
            _alerts.ClearAlert(ent, ent.Comp.Alert);
        }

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

        var mass = _nanomass.GetMass(occupant);
        if (HasComp<WGProteanFoldedComponent>(occupant))
        {
            args.PushMarkup(Loc.GetString("wg-protean-folded-examine"));
        }
        else if (occupant.Comp.ReformAt == null)
        {
            var percent = (int) Math.Clamp(mass / ent.Comp.ReformMass * 100f, 0f, 100f);
            args.PushMarkup(Loc.GetString("wg-protean-core-examine-dormant"));
            args.PushMarkup(Loc.GetString("wg-protean-core-examine-progress", ("percent", percent)));
        }
        else
        {
            args.PushMarkup(Loc.GetString(Shortfall(ent, mass) > 0f ? "wg-protean-seed-examine-rebuilding" : "wg-protean-seed-examine-rebuilding-whole"));
        }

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
        return PlayerEntity(uid) != null;
    }

    /// <summary>Where the body's connected player is: in it, or the ghost they can return from.</summary>
    private EntityUid? PlayerEntity(EntityUid uid)
    {
        if (HasComp<ActorComponent>(uid))
            return uid;

        return _mind.TryGetMind(uid, out _, out var mind)
            && mind.VisitingEntity is { } ghost
            && HasComp<ActorComponent>(ghost)
            && TryComp(ghost, out GhostComponent? ghostComp)
            && ghostComp.CanReturnToBody
            ? ghost
            : null;
    }

    /// <summary>
    /// A player who ghosts out of their seed only looks around: the body is alive, so the stock rule would cut them off
    /// from it for good. Being made to ghost, by cryo or an admin, still does.
    /// </summary>
    private void OnGhostAttempt(GhostAttemptHandleEvent args)
    {
        if (args.Handled
            || !args.CanReturnGlobal
            || args.Mind.PreventGhosting
            || args.Mind.VisitingEntity != null
            || args.Mind.OwnedEntity is not { } body
            || !TryComp(body, out WGProteanDormantComponent? dormant)
            || !_mind.TryGetMind(body, out var mindId, out var mind))
            return;

        args.Handled = true;
        args.Result = _ghost.SpawnGhost((mindId, mind), dormant.Seed, canReturn: true) != null;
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

        var replacement = SpawnAttachedTo(MetaData(ent).EntityPrototype?.ID, coords);
        EnterSeed(occupant, (replacement, EnsureComp<WGProteanSeedComponent>(replacement)));
        _nanomass.SetMass(occupant.Owner, mass);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(occupant.Owner):player} grew a new seed at {coords:coordinates} after theirs was deleted");
    }
}
