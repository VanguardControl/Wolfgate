using System.Numerics;
using Content.Server._WG.Wolfmed.Stasis;
using Content.Server._WG.Lattice;
using Content.Server._WG.Wolfmed.Wounds;
using Content.Server.NPC;
using Content.Server.NPC.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction.Components;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Proteans;

/// <summary>
/// A worn Protean acting for itself from its host's back (<see cref="WGProteanAbilitiesComponent"/>): three shots of its
/// own mass, a whip grown into the host's hand, a decoy of the host, a hostile cell set on a target, a blob that rolls
/// off to fetch an item, and tending the host's wounds. Everything is paid in nanomass and acts from where the host
/// stands, since the Protean itself is inside the harness.
/// </summary>
public sealed class WGProteanAbilitiesSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private PhysicsSystem _physics = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WoundBleedingSystem _bleeding = default!;
    [Dependency] private WolfmedEmbeddedRemovalSystem _embedded = default!;
    [Dependency] private WolfmedStasisSystem _stasis = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private WGProteanWornSystem _worn = default!;

    private static readonly ProtoId<DamageGroupPrototype> Brute = "Brute";
    private static readonly ProtoId<DamageGroupPrototype> Burn = "Burn";
    private static readonly ProtoId<ItemSizePrototype> LargeSize = "Large";

    /// <summary>A fetching blob takes its item, or hands it over, this close.</summary>
    private const float FetchReach = 1.0f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanAbilitiesComponent, WGProteanWornEvent>(OnWorn);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanShotActionEvent>(OnShot);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanShotModeActionEvent>(OnShotMode);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanWhipActionEvent>(OnWhip);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanDecoyActionEvent>(OnDecoy);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanCellActionEvent>(OnCell);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanFetchActionEvent>(OnFetch);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanKnitActionEvent>(OnKnit);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanDrawActionEvent>(OnDraw);
        SubscribeLocalEvent<WGProteanFetchComponent, EntityTerminatingEvent>(OnFetchTerminating);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanConsoleActionEvent>(OnConsole);
        SubscribeLocalEvent<WGProteanAbilitiesComponent, SelfBeforeGunShotEvent>(OnGunShot);
        SubscribeLocalEvent<WGProteanAbilitiesComponent, WGDriftResistEvent>(OnProteanDrift);
        SubscribeLocalEvent<WGProteanHostComponent, WGDriftResistEvent>(OnHostDrift);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var abilities = EntityQueryEnumerator<WGProteanAbilitiesComponent>();
        while (abilities.MoveNext(out var uid, out var comp))
        {
            // The whip is part of the Protean: it goes when the Protean lets go.
            if (comp.GrownWhip is { } whip && (TerminatingOrDeleted(whip) || !HasComp<WGProteanWornComponent>(uid)))
            {
                comp.GrownWhip = null;
                if (!TerminatingOrDeleted(whip))
                    QueueDel(whip);
            }
        }

        var blobs = EntityQueryEnumerator<WGProteanFetchComponent>();
        while (blobs.MoveNext(out var uid, out var fetch))
        {
            UpdateFetch((uid, fetch));
        }
    }

    /// <summary>Re-applies the cooldowns still running from before the Protean let go.</summary>
    private void OnWorn(Entity<WGProteanAbilitiesComponent> ent, ref WGProteanWornEvent args)
    {
        if (!TryComp(ent, out WGProteanWornComponent? worn))
            return;

        var now = _timing.CurTime;
        foreach (var action in worn.Actions)
        {
            if (MetaData(action).EntityPrototype?.ID is { } id
                && ent.Comp.Ready.TryGetValue(id, out var ready)
                && ready > now)
                _actions.SetCooldown(action, now, ready);
        }
    }

    /// <summary>
    /// Checks the action is off cooldown and the Protean has the mass, tells it why not, and otherwise spends the mass
    /// and starts the cooldown.
    /// </summary>
    private bool TryPay(Entity<WGProteanWornComponent> ent, WGProteanAbilitiesComponent abilities, EntityUid action, float cost, TimeSpan cooldown)
    {
        var now = _timing.CurTime;
        var id = MetaData(action).EntityPrototype?.ID;
        if (id != null && abilities.Ready.TryGetValue(id, out var ready) && ready > now)
            return false;

        if (_nanomass.GetMass(ent) < cost)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-not-enough"), ent.Comp.Host, ent);
            return false;
        }

        _nanomass.SpendMass(ent.Owner, cost);
        StartCooldown(abilities, action, cooldown);
        return true;
    }

    private void StartCooldown(WGProteanAbilitiesComponent abilities, EntityUid action, TimeSpan cooldown)
    {
        var now = _timing.CurTime;
        if (MetaData(action).EntityPrototype?.ID is { } id)
            abilities.Ready[id] = now + cooldown;
        _actions.SetCooldown(action, now, now + cooldown);
    }

    private void Refund(EntityUid protean, float cost)
    {
        _nanomass.SetMass(protean, _nanomass.GetMass(protean) + cost);
    }

    private void Log(EntityUid protean, EntityUid host, string what)
    {
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(protean):player} {what} from {ToPrettyString(host):host}");
    }

    /// <summary>Fires the chosen shot from the host toward the target; the shots ignore the host and the harness.</summary>
    private void OnShot(Entity<WGProteanWornComponent> ent, ref WGProteanShotActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out WGProteanAbilitiesComponent? abilities))
            return;

        var host = ent.Comp.Host;
        if (CurrentShot(ent, abilities) is not { } shot)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-shot-no-charge"), host, ent);
            return;
        }

        var from = _transform.GetMapCoordinates(host);
        var to = _transform.ToMapCoordinates(args.Target);
        var direction = to.Position - from.Position;
        if (from.MapId != to.MapId || direction.LengthSquared() < 0.01f)
            return;

        if (!TryPay(ent, abilities, args.Action, shot.Cost, shot.Cooldown))
            return;

        args.Handled = true;
        var velocity = _physics.GetMapLinearVelocity(host);
        var coords = Transform(host).Coordinates;
        for (var i = 0; i < shot.Count; i++)
        {
            var offset = shot.Count > 1 ? shot.Spread * ((float) i / (shot.Count - 1) - 0.5f) : 0f;
            var aimed = Angle.FromDegrees(offset).RotateVec(direction);
            var bolt = Spawn(shot.Projectile, coords);
            _gun.ShootProjectile(bolt, aimed, velocity, ent.Comp.Harness, host, shot.Speed);
        }

        Log(ent, host, $"fired a {abilities.Shot} shot");
    }

    /// <summary>Cycles heavy, spray and steady shots.</summary>
    private void OnShotMode(Entity<WGProteanWornComponent> ent, ref WGProteanShotModeActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out WGProteanAbilitiesComponent? abilities))
            return;

        args.Handled = true;
        // Heavy, spray, steady, caustic, then the stun shot only on police plates.
        abilities.Shot = abilities.Shot switch
        {
            WGProteanShot.Heavy => WGProteanShot.Spray,
            WGProteanShot.Spray => WGProteanShot.Steady,
            WGProteanShot.Steady => WGProteanShot.Caustic,
            WGProteanShot.Caustic when StunPlated(ent, abilities) => WGProteanShot.Stun,
            _ => WGProteanShot.Heavy,
        };
        Dirty(ent, abilities);
        _popup.PopupEntity(Loc.GetString("wg-protean-shot-mode", ("mode", abilities.Shot.ToString())), ent.Comp.Host, ent);
    }

    /// <summary>The pattern of the Protean's plates, from its harness.</summary>
    private ProtoId<ModPatternPrototype>? Plates(Entity<WGProteanWornComponent> ent)
    {
        return TryComp(ent.Comp.Harness, out ModSuitComponent? suit) ? suit.Pattern : null;
    }

    private bool StunPlated(Entity<WGProteanWornComponent> ent, WGProteanAbilitiesComponent abilities)
    {
        return Plates(ent) is { } plates && abilities.StunPlates.Contains(plates);
    }

    /// <summary>The shot the chosen mode fires with these plates, or null for a stun shot the plates can't charge.</summary>
    private WGProteanShotEntry? CurrentShot(Entity<WGProteanWornComponent> ent, WGProteanAbilitiesComponent abilities)
    {
        if (abilities.Shot == WGProteanShot.Stun && !StunPlated(ent, abilities))
            return null;

        if (Plates(ent) is { } plates
            && abilities.PlateShots.TryGetValue(plates, out var variants)
            && variants.TryGetValue(abilities.Shot, out var variant))
            return variant;

        return abilities.Shots.GetValueOrDefault(abilities.Shot);
    }

    /// <summary>
    /// Opens a console the host stands at for the Protean riding them, so it can watch, fly or fire from their back.
    /// </summary>
    private void OnConsole(Entity<WGProteanWornComponent> ent, ref WGProteanConsoleActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out WGProteanAbilitiesComponent? abilities))
            return;

        var host = ent.Comp.Host;
        var console = args.Target;
        var hostAt = _transform.GetMapCoordinates(host);
        var consoleAt = _transform.GetMapCoordinates(console);
        if (!TryComp(console, out ActivatableUIComponent? ui) || ui.Key is not { } key
            || hostAt.MapId != consoleAt.MapId
            || (hostAt.Position - consoleAt.Position).Length() > abilities.ConsoleReach)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-console-refuse"), host, ent);
            return;
        }

        args.Handled = true;
        _ui.OpenUi(console, key, ent.Owner);
        Log(ent, host, $"opened {ToPrettyString(console)}");
    }

    /// <summary>
    /// A Protean can fire a light gun as anyone can. A heavy one, wielded in both hands or Large and up, kicks pieces of
    /// it loose as slurry with every shot, and one too thin to spare them can't fire it.
    /// </summary>
    private void OnGunShot(Entity<WGProteanAbilitiesComponent> ent, ref SelfBeforeGunShotEvent args)
    {
        if (args.Cancelled)
            return;

        var gun = args.Gun.Owner;
        var perShot = HasComp<GunRequiresWieldComponent>(gun) ? ent.Comp.WieldedRecoilMass
            : TryComp(gun, out ItemComponent? item) && _item.GetSizePrototype(item.Size).Weight >= _item.GetSizePrototype(LargeSize).Weight
                ? ent.Comp.RecoilMass
                : 0f;
        if (perShot <= 0f)
            return;

        var cost = perShot * Math.Max(args.Ammo.Count, 1);
        if (_nanomass.GetMass(ent) < cost)
        {
            args.Cancel();
            _popup.PopupEntity(Loc.GetString("wg-protean-gun-too-thin"), ent, ent);
            return;
        }

        _nanomass.SpendMass(ent.Owner, cost);
        if (TryComp(ent, out WGNanomassComponent? nanomass))
            _nanomass.SpillSlurry(_transform.GetMoverCoordinates(ent), nanomass.SlurryPrototype, cost);
    }

    /// <summary>The Coda that made a Protean has less hold on it.</summary>
    private void OnProteanDrift(Entity<WGProteanAbilitiesComponent> ent, ref WGDriftResistEvent args)
    {
        args.Multiplier *= ent.Comp.DriftFelt;
    }

    /// <summary>A host keeps some Drift off for wearing a Protean, and more for each slot it covers on bare skin.</summary>
    private void OnHostDrift(Entity<WGProteanHostComponent> ent, ref WGDriftResistEvent args)
    {
        if (!TryComp(ent.Comp.Protean, out WGProteanAbilitiesComponent? abilities)
            || !TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn)
            || !TryComp(worn.Harness, out ModSuitComponent? suit))
            return;

        var contact = _worn.Contact((worn.Harness, suit));
        args.Multiplier *= 1f - Math.Clamp(abilities.HostDriftBase + abilities.HostDriftPerContact * contact, 0f, 1f);
    }

    /// <summary>Grows the whip into a free hand of the host; it can't be dropped and dissolves when it runs out.</summary>
    private void OnWhip(Entity<WGProteanWornComponent> ent, ref WGProteanWhipActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out WGProteanAbilitiesComponent? abilities))
            return;

        var host = ent.Comp.Host;
        if (abilities.GrownWhip is { } old && !TerminatingOrDeleted(old))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-whip-already"), host, ent);
            return;
        }

        if (!_hands.TryGetEmptyHand(host, out _))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-whip-no-hand"), host, ent);
            return;
        }

        if (!TryPay(ent, abilities, args.Action, abilities.WhipCost, abilities.WhipCooldown))
            return;

        var whip = Spawn(abilities.Whip, Transform(host).Coordinates);
        if (!_hands.TryPickupAnyHand(host, whip, checkActionBlocker: false, animate: false))
        {
            Del(whip);
            Refund(ent, abilities.WhipCost);
            return;
        }

        args.Handled = true;
        EnsureComp<UnremoveableComponent>(whip).DeleteOnDrop = true;
        abilities.GrownWhip = whip;
        _popup.PopupEntity(Loc.GetString("wg-protean-whip-others", ("host", Identity.Entity(host, EntityManager))), host);
        Log(ent, host, "grew a whip");
    }

    /// <summary>Splits off a decoy of the host that wanders away; it pops when struck, as a hologram does.</summary>
    private void OnDecoy(Entity<WGProteanWornComponent> ent, ref WGProteanDecoyActionEvent args)
    {
        if (args.Handled
            || !TryComp(ent, out WGProteanAbilitiesComponent? abilities)
            || !TryPay(ent, abilities, args.Action, abilities.DecoyCost, abilities.DecoyCooldown))
            return;

        args.Handled = true;
        var host = ent.Comp.Host;
        var decoy = Spawn(abilities.Decoy, Transform(host).Coordinates);
        _transform.SetWorldRotation(decoy, _transform.GetWorldRotation(host));

        var holo = EnsureComp<WGHoloDecoyComponent>(decoy);
        holo.Source = host;
        Dirty(decoy, holo);
        _meta.SetEntityName(decoy, Identity.Name(host, EntityManager));
        _meta.SetEntityDescription(decoy, MetaData(host).EntityDescription);
        if (TryComp<MovementSpeedModifierComponent>(host, out var move))
            _speed.ChangeBaseSpeed(decoy, move.CurrentWalkSpeed, move.CurrentSprintSpeed, move.Acceleration);

        Log(ent, host, "split off a decoy");
    }

    /// <summary>Sets a hostile cell on a creature; it keeps off the host and dissolves after a while.</summary>
    private void OnCell(Entity<WGProteanWornComponent> ent, ref WGProteanCellActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out WGProteanAbilitiesComponent? abilities))
            return;

        var host = ent.Comp.Host;
        var target = args.Target;
        if (target == host || target == ent.Owner || !HasComp<MobStateComponent>(target))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-cell-refuse"), host, ent);
            return;
        }

        if (!TryPay(ent, abilities, args.Action, abilities.CellCost, abilities.CellCooldown))
            return;

        args.Handled = true;
        var cell = Spawn(abilities.Cell, Transform(host).Coordinates);
        EnsureComp<WGProteanCellComponent>(cell).Host = host;
        _faction.IgnoreEntity(cell, host);
        _faction.AggroEntity(cell, target);
        _npc.SetBlackboard(cell, NPCBlackboard.CurrentOrderedTarget, target);
        _npc.SetBlackboard(cell, NPCBlackboard.FollowTarget, new EntityCoordinates(host, Vector2.Zero));

        _popup.PopupEntity(Loc.GetString("wg-protean-cell-others", ("host", Identity.Entity(host, EntityManager))), host);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} set a hostile cell on {ToPrettyString(target):target} from {ToPrettyString(host):host}");
    }

    /// <summary>
    /// Drops a share of the Protean's mass as a blob that rolls to the item, takes it and brings it back to the host. The
    /// mass rejoins when it arrives.
    /// </summary>
    private void OnFetch(Entity<WGProteanWornComponent> ent, ref WGProteanFetchActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out WGProteanAbilitiesComponent? abilities))
            return;

        var host = ent.Comp.Host;
        var item = args.Target;
        if (!HasComp<ItemComponent>(item) || Transform(item).Anchored || _container.IsEntityInContainer(item))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-fetch-refuse"), host, ent);
            return;
        }

        var share = _nanomass.GetMass(ent) * abilities.FetchShare;
        if (share < abilities.FetchMinimum)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-not-enough"), ent.Comp.Host, ent);
            return;
        }

        var now = _timing.CurTime;
        if (MetaData(args.Action).EntityPrototype?.ID is { } id && abilities.Ready.TryGetValue(id, out var ready) && ready > now)
            return;

        args.Handled = true;
        _nanomass.SpendMass(ent.Owner, share);
        StartCooldown(abilities, args.Action, abilities.FetchCooldown);

        var blob = Spawn(abilities.Fetcher, Transform(host).Coordinates);
        var fetch = EnsureComp<WGProteanFetchComponent>(blob);
        fetch.Protean = ent;
        fetch.Item = item;
        fetch.Mass = share;
        _container.EnsureContainer<ContainerSlot>(blob, WGProteanFetchComponent.Container);
        _npc.SetBlackboard(blob, NPCBlackboard.FollowTarget, Transform(item).Coordinates);
        Log(ent, host, $"sent a blob after {ToPrettyString(item)}");
    }

    /// <summary>Takes the item once beside it, then heads for the host and rejoins beside them.</summary>
    private void UpdateFetch(Entity<WGProteanFetchComponent> ent)
    {
        if (TerminatingOrDeleted(ent) || !TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn) || TerminatingOrDeleted(worn.Host))
        {
            QueueDel(ent);
            return;
        }

        var host = worn.Host;
        var here = _transform.GetMapCoordinates(ent);
        if (!ent.Comp.Carrying)
        {
            // Someone else picked it up first: come home empty.
            if (TerminatingOrDeleted(ent.Comp.Item) || _container.IsEntityInContainer(ent.Comp.Item))
            {
                ent.Comp.Carrying = true;
                _npc.SetBlackboard(ent, NPCBlackboard.FollowTarget, new EntityCoordinates(host, Vector2.Zero));
                return;
            }

            var itemAt = _transform.GetMapCoordinates(ent.Comp.Item);
            if (itemAt.MapId != here.MapId || (itemAt.Position - here.Position).Length() > FetchReach)
                return;

            var slot = _container.EnsureContainer<ContainerSlot>(ent, WGProteanFetchComponent.Container);
            _container.Insert(ent.Comp.Item, slot, force: true);
            ent.Comp.Carrying = true;
            _npc.SetBlackboard(ent, NPCBlackboard.FollowTarget, new EntityCoordinates(host, Vector2.Zero));
            return;
        }

        var hostAt = _transform.GetMapCoordinates(host);
        if (hostAt.MapId != here.MapId || (hostAt.Position - here.Position).Length() > FetchReach)
            return;

        if (_container.TryGetContainer(ent, WGProteanFetchComponent.Container, out var container))
        {
            foreach (var carried in _container.EmptyContainer(container, true, Transform(host).Coordinates))
            {
                _hands.TryPickupAnyHand(host, carried, checkActionBlocker: false);
            }
        }

        Refund(ent.Comp.Protean, ent.Comp.Mass);
        ent.Comp.Mass = 0f;
        QueueDel(ent);
    }

    /// <summary>A blob destroyed or run out drops what it carried and spills its mass as slurry.</summary>
    private void OnFetchTerminating(Entity<WGProteanFetchComponent> ent, ref EntityTerminatingEvent args)
    {
        var coords = _transform.GetMoverCoordinates(ent);
        if (TerminatingOrDeleted(coords.EntityId))
            return;

        if (_container.TryGetContainer(ent, WGProteanFetchComponent.Container, out var container))
            _container.EmptyContainer(container, true, coords);

        if (ent.Comp.Mass > 0f && TryComp(ent.Comp.Protean, out WGNanomassComponent? nanomass))
            _nanomass.SpillSlurry(coords, nanomass.SlurryPrototype, ent.Comp.Mass);
    }

    /// <summary>Slows the host's bleeding on every part and closes some of their wounds.</summary>
    private void OnKnit(Entity<WGProteanWornComponent> ent, ref WGProteanKnitActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out WGProteanAbilitiesComponent? abilities))
            return;

        var host = ent.Comp.Host;
        if (!HasComp<WoundHostComponent>(host))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-knit-nothing"), host, ent);
            return;
        }

        if (!TryPay(ent, abilities, args.Action, abilities.KnitCost, abilities.KnitCooldown))
            return;

        args.Handled = true;
        var amount = FixedPoint2.New(abilities.KnitAmount);
        foreach (var (part, _) in _body.GetBodyChildren(host))
        {
            if (HasComp<WoundableComponent>(part))
                _bleeding.ReducePartBleeding(part, amount);
        }

        var left = amount;
        foreach (var group in new[] { Brute, Burn })
        {
            foreach (var type in _proto.Index(group).DamageTypes)
            {
                left = _stasis.CloseWounds(host, type, left);
            }
        }

        _popup.PopupEntity(Loc.GetString("wg-protean-knit-others", ("host", Identity.Entity(host, EntityManager))), host);
        Log(ent, host, "knit wounds");
    }

    /// <summary>Works one lodged round or shard out of the host, cleanly.</summary>
    private void OnDraw(Entity<WGProteanWornComponent> ent, ref WGProteanDrawActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out WGProteanAbilitiesComponent? abilities))
            return;

        var host = ent.Comp.Host;
        if (!TryComp(host, out WoundHostComponent? woundHost)
            || _embedded.FindEmbeddedWound(host, null, true) is not { } wound)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-draw-nothing"), host, ent);
            return;
        }

        if (!TryPay(ent, abilities, args.Action, abilities.DrawCost, abilities.DrawCooldown))
            return;

        args.Handled = true;
        if (_embedded.TryRemoveOne((host, woundHost), wound, ent, true) == null)
        {
            Refund(ent, abilities.DrawCost);
            return;
        }

        _popup.PopupEntity(Loc.GetString("wg-protean-draw-others", ("host", Identity.Entity(host, EntityManager))), host);
        Log(ent, host, "drew out a lodged round");
    }
}
