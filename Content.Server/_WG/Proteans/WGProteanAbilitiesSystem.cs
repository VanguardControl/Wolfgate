using System.Linq;
using System.Numerics;
using Content.Server._WG.Wolfmed.Stasis;
using Content.Server._WG.Lattice;
using Content.Server._WG.Wolfmed.Wounds;
using Content.Server.Explosion.Components;
using Content.Server.NPC;
using Content.Server.NPC.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Body.Systems;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Database;
using Content.Shared.Explosion.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Ranged;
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
/// stands, since the Protean itself is inside the harness. With nobody wearing it, the plainest shots, the whip, the
/// decoy and the cell act from its own body instead.
/// </summary>
public sealed partial class WGProteanAbilitiesSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private PhysicsSystem _physics = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanHarnessSystem _harness = default!;
    [Dependency] private WGProteanReachSystem _reach = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private WGProteanSeatSystem _seats = default!;
    [Dependency] private WGProteanSoundSystem _sounds = default!;
    [Dependency] private WGProteanWornSystem _worn = default!;
    [Dependency] private WoundBleedingSystem _bleeding = default!;
    [Dependency] private WolfmedEmbeddedRemovalSystem _embedded = default!;
    [Dependency] private WolfmedStasisSystem _stasis = default!;

    private static readonly ProtoId<DamageGroupPrototype> Brute = "Brute";
    private static readonly ProtoId<DamageGroupPrototype> Burn = "Burn";
    private static readonly ProtoId<DamageTypePrototype> Structural = "Structural";
    private static readonly ProtoId<ItemSizePrototype> LargeSize = "Large";

    /// <summary>A fetching blob takes its item, or hands it over, this close.</summary>
    private const float FetchReach = 1.0f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanAbilitiesComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGProteanAbilitiesComponent, WGProteanWornEvent>(OnWorn);
        SubscribeLocalEvent<WGProteanWornComponent, ComponentShutdown>(OnWornShutdown);
        SubscribeLocalEvent<WGProteanAbilitiesComponent, WGProteanShotActionEvent>(OnShot);
        SubscribeLocalEvent<WGProteanAbilitiesComponent, WGProteanShotModeActionEvent>(OnShotMode);
        SubscribeLocalEvent<WGProteanAbilitiesComponent, WGProteanWhipActionEvent>(OnWhip);
        SubscribeLocalEvent<WGProteanAbilitiesComponent, WGProteanDecoyActionEvent>(OnDecoy);
        SubscribeLocalEvent<WGProteanAbilitiesComponent, WGProteanCellActionEvent>(OnCell);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanFetchActionEvent>(OnFetch);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanKnitActionEvent>(OnKnit);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanDrawActionEvent>(OnDraw);
        SubscribeLocalEvent<WGProteanAbilitiesComponent, WGProteanDrivingEvent>(OnDriving);
        SubscribeLocalEvent<WGProteanControlledComponent, WGProteanKnitActionEvent>(OnDriverKnit);
        SubscribeLocalEvent<WGProteanControlledComponent, WGProteanDrawActionEvent>(OnDriverDraw);
        SubscribeLocalEvent<WGProteanFetchComponent, EntityTerminatingEvent>(OnFetchTerminating);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanConsoleActionEvent>(OnConsole);
        SubscribeLocalEvent<WGProteanAbilitiesComponent, SelfBeforeGunShotEvent>(OnGunShot);
        SubscribeLocalEvent<WGProteanAbilitiesComponent, WGDriftResistEvent>(OnProteanDrift);
        SubscribeLocalEvent<WGProteanHostComponent, WGDriftResistEvent>(OnHostDrift);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Paused bodies too: one that took another shape keeps no whip.
        var abilities = AllEntityQuery<WGProteanAbilitiesComponent>();
        while (abilities.MoveNext(out var uid, out var comp))
        {
            // The whip is part of the Protean: it goes when the Protean puts it on, lets go, or loses its shape.
            if (comp.GrownWhip is { } whip && (TerminatingOrDeleted(whip) || Transform(whip).ParentUid != ActsFrom(uid)))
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

    private void OnMapInit(Entity<WGProteanAbilitiesComponent> ent, ref MapInitEvent args)
    {
        if (!HasComp<WGProteanWornComponent>(ent))
            GrantOwn(ent);
    }

    /// <summary>The worn actions take over from its own, cooldowns still running included.</summary>
    private void OnWorn(Entity<WGProteanAbilitiesComponent> ent, ref WGProteanWornEvent args)
    {
        foreach (var action in ent.Comp.OwnActionEntities)
        {
            _actions.RemoveAction(ent.Owner, action);
        }

        ent.Comp.OwnActionEntities.Clear();
        if (TryComp(ent, out WGProteanWornComponent? worn))
            ResumeCooldowns(ent, worn.Actions);
    }

    /// <summary>On its own again, a Protean gets its own actions back, with a shot chosen that it can make alone.</summary>
    private void OnWornShutdown(Entity<WGProteanWornComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent) || !TryComp(ent, out WGProteanAbilitiesComponent? abilities))
            return;

        GrantOwn((ent.Owner, abilities));
        if (abilities.OwnShots.Contains(abilities.Shot))
            return;

        abilities.Shot = abilities.OwnShots.FirstOrDefault(WGProteanShot.Steady);
        Dirty(ent.Owner, abilities);
    }

    private void GrantOwn(Entity<WGProteanAbilitiesComponent> ent)
    {
        if (ent.Comp.OwnActionEntities.Count > 0)
            return;

        foreach (var proto in ent.Comp.OwnActions.Keys)
        {
            EntityUid? action = null;
            if (_actions.AddAction(ent, ref action, proto) && action is { } added)
                ent.Comp.OwnActionEntities.Add(added);
        }

        ResumeCooldowns(ent, ent.Comp.OwnActionEntities);
    }

    /// <summary>Re-applies the cooldowns still running from before the Protean was put on or let go.</summary>
    private void ResumeCooldowns(Entity<WGProteanAbilitiesComponent> ent, List<EntityUid> actions)
    {
        var now = _timing.CurTime;
        foreach (var action in actions)
        {
            if (ReadyKey(ent, action) is { } id && ent.Comp.Ready.TryGetValue(id, out var ready) && ready > now)
                _actions.SetCooldown(action, now, ready);
        }
    }

    /// <summary>What an action's cooldown is kept under; its own actions share the worn ones'.</summary>
    private string? ReadyKey(WGProteanAbilitiesComponent abilities, EntityUid action)
    {
        if (MetaData(action).EntityPrototype?.ID is not { } id)
            return null;

        return abilities.OwnActions.TryGetValue(id, out var worn) ? worn.Id : id;
    }

    /// <summary>
    /// The body a Protean acts from: its host's while worn, otherwise its own. Null in its seed, in another shape or
    /// inside something.
    /// </summary>
    private EntityUid? ActsFrom(EntityUid protean)
    {
        if (TryComp(protean, out WGProteanWornComponent? worn))
            return worn.Host;

        return Paused(protean)
               || HasComp<WGProteanDormantComponent>(protean)
               || HasComp<WGProteanMimicComponent>(protean)
               || _container.IsEntityInContainer(protean)
            ? null
            : protean;
    }

    /// <summary><see cref="ActsFrom"/>, telling the Protean when it has no body to act from.</summary>
    private bool TryActFrom(EntityUid protean, out EntityUid from)
    {
        if (ActsFrom(protean) is { } body)
        {
            from = body;
            return true;
        }

        from = default;
        _popup.PopupEntity(Loc.GetString("wg-protean-own-shape"), protean, protean);
        return false;
    }

    /// <summary>
    /// <see cref="TryActFrom"/> for a shot, the whip, the double and the biter, which need a body that is alive with its
    /// hands free: killing or cuffing a host stops their rider fighting from their back.
    /// </summary>
    private bool TryAttackFrom(EntityUid protean, out EntityUid from)
    {
        if (!TryActFrom(protean, out from))
            return false;

        var own = from == protean;
        LocId? refusal = _mobState.IsDead(from) ? "wg-protean-attack-dead"
            : TryComp(from, out CuffableComponent? cuffable) && _cuffs.IsCuffed((from, cuffable))
                ? own ? "wg-protean-own-attack-cuffed" : "wg-protean-attack-cuffed"
                : null;
        if (refusal is not { } line)
            return true;

        _popup.PopupEntity(Loc.GetString(line), from, _seats.Seat(protean));
        return false;
    }

    /// <summary>The harness is holding plates on a host, who would lose them if the Protean ran thin.</summary>
    private bool HoldsPlates(EntityUid protean)
    {
        return HasComp<WGProteanWornComponent>(protean)
               && _harness.GetHarness(protean) is { } harness
               && _modSuit.GetDeployedParts((harness.Owner, harness.Comp2)).Any();
    }

    /// <summary>
    /// Puts <see cref="WGProteanAbilitiesComponent.DriverActions"/> on the body the Protean drives, on the cooldowns they
    /// had. A dead body's hands don't work, but it is the Protean that does this, not the body.
    /// </summary>
    private void OnDriving(Entity<WGProteanAbilitiesComponent> ent, ref WGProteanDrivingEvent args)
    {
        if (!TryComp(args.Host, out WGProteanControlledComponent? driven))
            return;

        foreach (var proto in ent.Comp.DriverActions)
        {
            EntityUid? action = null;
            if (!_actions.AddAction(args.Host, ref action, out var data, proto) || action is not { } added)
                continue;

            data.CheckConsciousness = false;
            Dirty(added, data);
            driven.DriverActions.Add(added);
        }

        ResumeCooldowns(ent, driven.DriverActions);
    }

    private void OnDriverKnit(Entity<WGProteanControlledComponent> ent, ref WGProteanKnitActionEvent args)
    {
        if (TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn))
            OnKnit((ent.Comp.Protean, worn), ref args);
    }

    private void OnDriverDraw(Entity<WGProteanControlledComponent> ent, ref WGProteanDrawActionEvent args)
    {
        if (TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn))
            OnDraw((ent.Comp.Protean, worn), ref args);
    }

    /// <summary>
    /// Checks the action is off cooldown and the Protean has the mass, tells it why not, and otherwise spends the mass
    /// and starts the cooldown. Keeping a reserve also refuses to spend what its host's plates need.
    /// </summary>
    private bool TryPay(Entity<WGProteanAbilitiesComponent> ent, EntityUid from, EntityUid action, float cost, TimeSpan cooldown, bool reserve = true)
    {
        if (ReadyKey(ent, action) is { } id && ent.Comp.Ready.TryGetValue(id, out var ready) && ready > _timing.CurTime)
            return false;

        var left = _nanomass.GetMass(ent) - cost;
        if (left < 0f || reserve && left < ent.Comp.PlateReserve && HoldsPlates(ent))
        {
            _popup.PopupEntity(Loc.GetString(left < 0f ? "wg-protean-not-enough" : "wg-protean-reserve"), from, _seats.Seat(ent));
            return false;
        }

        _nanomass.SpendMass(ent.Owner, cost);
        StartCooldown(ent, action, cooldown);
        return true;
    }

    private void StartCooldown(Entity<WGProteanAbilitiesComponent> ent, EntityUid action, TimeSpan cooldown)
    {
        var now = _timing.CurTime;
        if (ReadyKey(ent, action) is { } id)
            ent.Comp.Ready[id] = now + cooldown;
        _actions.SetCooldown(action, now, now + cooldown);

        // Used from the body it drives, the Protean's own copy waits with it.
        if (TryComp(ent, out WGProteanWornComponent? worn) && !worn.Actions.Contains(action))
            ResumeCooldowns(ent, worn.Actions);
    }

    private void Refund(EntityUid protean, float cost)
    {
        _nanomass.SetMass(protean, _nanomass.GetMass(protean) + cost);
    }

    private void Log(EntityUid protean, EntityUid host, string what)
    {
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(protean):player} {what} from {ToPrettyString(host):host}");
    }

    /// <summary>Fires the chosen shot from the host, or from itself, toward the target; the shots ignore whoever that is and the harness.</summary>
    private void OnShot(Entity<WGProteanAbilitiesComponent> ent, ref WGProteanShotActionEvent args)
    {
        if (args.Handled || !TryAttackFrom(ent, out var host))
            return;

        if (CurrentShot(ent) is not { } shot)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-shot-no-charge"), host, ent);
            return;
        }

        var from = _transform.GetMapCoordinates(host);
        var to = _transform.ToMapCoordinates(args.Target);
        var direction = to.Position - from.Position;
        if (from.MapId != to.MapId || direction.LengthSquared() < 0.01f)
            return;

        if (!TryPay(ent, host, args.Action, shot.Cost, shot.Cooldown))
            return;

        args.Handled = true;
        var harness = _harness.GetHarness(ent)?.Owner;
        var velocity = _physics.GetMapLinearVelocity(host);
        var coords = Transform(host).Coordinates;
        for (var i = 0; i < shot.Count; i++)
        {
            var offset = shot.Count > 1 ? shot.Spread * ((float) i / (shot.Count - 1) - 0.5f) : 0f;
            var aimed = Angle.FromDegrees(offset).RotateVec(direction);
            var bolt = Spawn(shot.Projectile, coords);
            _gun.ShootProjectile(bolt, aimed, velocity, harness, host, shot.Speed);
        }

        _sounds.Play(host, ent.Comp.Shot switch
        {
            WGProteanShot.Heavy => WGProteanSound.ShotHeavy,
            WGProteanShot.Spray => WGProteanSound.ShotSpray,
            WGProteanShot.Caustic => WGProteanSound.ShotCaustic,
            WGProteanShot.Stun => WGProteanSound.ShotCharged,
            _ => WGProteanSound.ShotSteady,
        });
        Log(ent, host, $"fired a {ent.Comp.Shot} shot");
    }

    /// <summary>Whether this shot can be made now: unworn, only the plain ones; the stun shot only from police plates.</summary>
    private bool Works(Entity<WGProteanAbilitiesComponent> ent, WGProteanShot shot)
    {
        if (!HasComp<WGProteanWornComponent>(ent))
            return ent.Comp.OwnShots.Contains(shot);

        return shot != WGProteanShot.Stun || Plates(ent) is { } plates && ent.Comp.StunPlates.Contains(plates);
    }

    /// <summary>The pattern of a worn Protean's plates, from its harness.</summary>
    private ProtoId<ModPatternPrototype>? Plates(EntityUid protean)
    {
        return HasComp<WGProteanWornComponent>(protean) ? _harness.GetHarness(protean)?.Comp2.Pattern : null;
    }

    /// <summary>The shot the chosen mode fires with these plates, or null for a stun shot the plates can't charge.</summary>
    private WGProteanShotEntry? CurrentShot(Entity<WGProteanAbilitiesComponent> ent)
    {
        return Works(ent, ent.Comp.Shot) ? EntryFor(ent, ent.Comp.Shot) : null;
    }

    /// <summary>What a shot is with these plates.</summary>
    private WGProteanShotEntry? EntryFor(Entity<WGProteanAbilitiesComponent> ent, WGProteanShot shot)
    {
        if (Plates(ent) is { } plates
            && ent.Comp.PlateShots.TryGetValue(plates, out var variants)
            && variants.TryGetValue(shot, out var variant))
            return variant;

        return ent.Comp.Shots.GetValueOrDefault(shot);
    }

    /// <summary>Cycles the shots that work now.</summary>
    private void OnShotMode(Entity<WGProteanAbilitiesComponent> ent, ref WGProteanShotModeActionEvent args)
    {
        if (args.Handled || !TryActFrom(ent, out var from))
            return;

        args.Handled = true;
        var shots = Enum.GetValues<WGProteanShot>();
        var at = Array.IndexOf(shots, ent.Comp.Shot);
        for (var i = 1; i <= shots.Length; i++)
        {
            var next = shots[(at + i) % shots.Length];
            if (!Works(ent, next))
                continue;

            SetShot(ent, next, from);
            return;
        }
    }

    private void SetShot(Entity<WGProteanAbilitiesComponent> ent, WGProteanShot shot, EntityUid from)
    {
        ent.Comp.Shot = shot;
        Dirty(ent);
        _popup.PopupEntity(Loc.GetString("wg-protean-shot-mode", ("mode", shot.ToString())), from, ent);
    }

    /// <summary>Chooses a shot, if the Protean can make it now.</summary>
    public bool TrySetShot(EntityUid protean, WGProteanShot shot)
    {
        if (!TryComp(protean, out WGProteanAbilitiesComponent? abilities) || !Works((protean, abilities), shot) || !TryActFrom(protean, out var from))
            return false;

        SetShot((protean, abilities), shot, from);
        return true;
    }

    /// <summary>The shots that work now, with what each fires.</summary>
    public IEnumerable<(WGProteanShot Shot, EntProtoId Projectile)> ShotsNow(EntityUid protean)
    {
        if (!TryComp(protean, out WGProteanAbilitiesComponent? abilities))
            yield break;

        foreach (var shot in Enum.GetValues<WGProteanShot>())
        {
            if (Works((protean, abilities), shot) && EntryFor((protean, abilities), shot) is { } entry)
                yield return (shot, entry.Projectile);
        }
    }

    /// <summary>
    /// Opens a console the host stands at for the Protean riding them, or closes it again, as if the Protean had pressed
    /// it: power, locks, company and access are asked of the Protean. <see cref="WGProteanReachSystem"/> keeps it open.
    /// </summary>
    private void OnConsole(Entity<WGProteanWornComponent> ent, ref WGProteanConsoleActionEvent args)
    {
        if (args.Handled)
            return;

        var host = ent.Comp.Host;
        var console = args.Target;
        if (!TryComp(console, out ActivatableUIComponent? ui) || ui.Key is not { } key || !_reach.AtHost(ent, console))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-console-refuse"), host, ent);
            return;
        }

        var wasOpen = _ui.IsUiOpen(console, key, ent.Owner);
        _interaction.InteractionActivate(ent, console, checkAccess: false);
        if (_ui.IsUiOpen(console, key, ent.Owner) == wasOpen)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-console-denied"), host, ent);
            return;
        }

        args.Handled = true;
        Log(ent, host, $"{(wasOpen ? "closed" : "opened")} {ToPrettyString(console)}");
    }

    /// <summary>
    /// A Protean can fire a light gun as anyone can. A heavy one, wielded in both hands or Large and up, kicks pieces of
    /// it loose as slurry, more the harder the shot hits, and one too thin to spare them can't fire it.
    /// </summary>
    private void OnGunShot(Entity<WGProteanAbilitiesComponent> ent, ref SelfBeforeGunShotEvent args)
    {
        if (args.Cancelled)
            return;

        var gun = args.Gun;
        if (!HasComp<GunRequiresWieldComponent>(gun)
            && (!TryComp(gun, out ItemComponent? item)
                || _item.GetSizePrototype(item.Size).Weight < _item.GetSizePrototype(LargeSize).Weight))
            return;

        var modifier = new GunDamageModifierEvent(gun.Comp.DamageModifier);
        RaiseLocalEvent(gun, ref modifier);
        var cost = 0f;
        foreach (var (round, shootable) in args.Ammo)
        {
            cost += Recoil(ent, round, shootable, modifier.Modifier);
        }

        if (cost <= 0f)
            return;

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

    /// <summary>The mass one round kicks loose: by its damage, every pellet counted, or a flat amount for a warhead.</summary>
    private float Recoil(WGProteanAbilitiesComponent abilities, EntityUid? round, IShootable shootable, float modifier)
    {
        if (shootable is CartridgeAmmoComponent { Spent: true })
            return 0f;

        // A cartridge fires another prototype; anything else fires itself.
        EntityPrototype? proto = null;
        if (shootable is CartridgeAmmoComponent cartridge)
            _proto.TryIndex(cartridge.Prototype, out proto);
        else if (round is { } fired)
            proto = MetaData(fired).EntityPrototype;

        if (proto == null)
            return abilities.RecoilFloor;

        var damage = Harm(proto);
        if (proto.TryComp(out ProjectileSpreadComponent? spread, Factory) && _proto.TryIndex(spread.Proto, out var pellet))
            damage += Harm(pellet) * Math.Max(spread.Count - 1, 0);

        // What a grenade or rocket does it does where it lands, so its own damage says nothing about the launch.
        var floor = proto.HasComp<TriggerOnCollideComponent>(Factory) || proto.HasComp<ExplosiveComponent>(Factory)
            ? abilities.WarheadRecoil
            : abilities.RecoilFloor;
        return Math.Max(damage * modifier * abilities.RecoilPerDamage, floor);
    }

    /// <summary>Damage one bullet, beam or bolt does to a body; the extra some do to walls is no part of its kick.</summary>
    private float Harm(EntityPrototype proto)
    {
        var damage = proto.TryComp(out ProjectileComponent? projectile, Factory) ? projectile.Damage
            : proto.TryComp(out HitscanBasicDamageComponent? hitscan, Factory) ? hitscan.Damage
            : null;
        return damage == null ? 0f : (damage.GetTotal() - damage.DamageDict.GetValueOrDefault(Structural.Id)).Float();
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

    /// <summary>Grows the whip into a free hand of the host, or its own; it can't be dropped and dissolves when it runs out.</summary>
    private void OnWhip(Entity<WGProteanAbilitiesComponent> ent, ref WGProteanWhipActionEvent args)
    {
        if (args.Handled || !TryAttackFrom(ent, out var host))
            return;

        var own = host == ent.Owner;
        var abilities = ent.Comp;
        if (abilities.GrownWhip is { } old && !TerminatingOrDeleted(old))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-whip-already"), host, ent);
            return;
        }

        if (!_hands.TryGetEmptyHand(host, out _))
        {
            _popup.PopupEntity(Loc.GetString(own ? "wg-protean-own-whip-no-hand" : "wg-protean-whip-no-hand"), host, ent);
            return;
        }

        if (!TryPay(ent, host, args.Action, abilities.WhipCost, abilities.WhipCooldown))
            return;

        var whip = SpawnAttachedTo(abilities.Whip, Transform(host).Coordinates);
        if (!_hands.TryPickupAnyHand(host, whip, checkActionBlocker: false, animate: false))
        {
            Del(whip);
            Refund(ent, abilities.WhipCost);
            return;
        }

        args.Handled = true;
        EnsureComp<UnremoveableComponent>(whip).DeleteOnDrop = true;
        abilities.GrownWhip = whip;
        _popup.PopupEntity(Loc.GetString(own ? "wg-protean-own-whip-others" : "wg-protean-whip-others", ("host", Identity.Entity(host, EntityManager))), host);
        _sounds.Play(host, WGProteanSound.Whip);
        Log(ent, host, "grew a whip");
    }

    /// <summary>Splits off a decoy of the host, or of itself, that wanders away; it pops when struck, as a hologram does.</summary>
    private void OnDecoy(Entity<WGProteanAbilitiesComponent> ent, ref WGProteanDecoyActionEvent args)
    {
        if (args.Handled
            || !TryAttackFrom(ent, out var host)
            || !TryPay(ent, host, args.Action, ent.Comp.DecoyCost, ent.Comp.DecoyCooldown))
            return;

        args.Handled = true;
        var decoy = SpawnAttachedTo(ent.Comp.Decoy, Transform(host).Coordinates);
        _transform.SetWorldRotation(decoy, _transform.GetWorldRotation(host));

        var holo = EnsureComp<WGHoloDecoyComponent>(decoy);
        holo.Source = host;
        Dirty(decoy, holo);
        _sounds.Play(host, WGProteanSound.Decoy);
        _meta.SetEntityName(decoy, Identity.Name(host, EntityManager));
        _meta.SetEntityDescription(decoy, MetaData(host).EntityDescription);
        if (TryComp<MovementSpeedModifierComponent>(host, out var move))
            _speed.ChangeBaseSpeed(decoy, move.CurrentWalkSpeed, move.CurrentSprintSpeed, move.Acceleration);

        Log(ent, host, "split off a decoy");
    }

    /// <summary>Sets a hostile cell on a creature; it keeps off the host and the Protean and dissolves after a while.</summary>
    private void OnCell(Entity<WGProteanAbilitiesComponent> ent, ref WGProteanCellActionEvent args)
    {
        if (args.Handled || !TryAttackFrom(ent, out var host))
            return;

        var abilities = ent.Comp;
        var target = args.Target;
        if (target == host || target == ent.Owner || !HasComp<MobStateComponent>(target))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-cell-refuse"), host, ent);
            return;
        }

        if (!TryPay(ent, host, args.Action, abilities.CellCost, abilities.CellCooldown))
            return;

        args.Handled = true;
        var cell = SpawnAttachedTo(abilities.Cell, Transform(host).Coordinates);
        EnsureComp<WGProteanCellComponent>(cell).Host = host;
        _faction.IgnoreEntity(cell, host);
        _faction.IgnoreEntity(cell, ent.Owner);
        _faction.AggroEntity(cell, target);
        _npc.SetBlackboard(cell, NPCBlackboard.CurrentOrderedTarget, target);
        _npc.SetBlackboard(cell, NPCBlackboard.FollowTarget, new EntityCoordinates(host, Vector2.Zero));

        _popup.PopupEntity(Loc.GetString(host == ent.Owner ? "wg-protean-own-cell-others" : "wg-protean-cell-others", ("host", Identity.Entity(host, EntityManager))), host);
        _sounds.Play(host, WGProteanSound.Cell);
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
        StartCooldown((ent, abilities), args.Action, abilities.FetchCooldown);

        var blob = SpawnAttachedTo(abilities.Fetcher, Transform(host).Coordinates);
        var fetch = EnsureComp<WGProteanFetchComponent>(blob);
        fetch.Protean = ent;
        fetch.Item = item;
        fetch.Mass = share;
        _container.EnsureContainer<ContainerSlot>(blob, WGProteanFetchComponent.Container);
        _npc.SetBlackboard(blob, NPCBlackboard.FollowTarget, Transform(item).Coordinates);
        _sounds.Play(host, WGProteanSound.Fetch);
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
            _popup.PopupEntity(Loc.GetString("wg-protean-knit-nothing"), host, _seats.Seat(ent));
            return;
        }

        if (!TryPay((ent, abilities), host, args.Action, abilities.KnitCost, abilities.KnitCooldown, reserve: false))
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
        _sounds.Play(host, WGProteanSound.Knit);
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
            _popup.PopupEntity(Loc.GetString("wg-protean-draw-nothing"), host, _seats.Seat(ent));
            return;
        }

        if (!TryPay((ent, abilities), host, args.Action, abilities.DrawCost, abilities.DrawCooldown, reserve: false))
            return;

        args.Handled = true;
        if (_embedded.TryRemoveOne((host, woundHost), wound, ent, true) == null)
        {
            Refund(ent, abilities.DrawCost);
            return;
        }

        _popup.PopupEntity(Loc.GetString("wg-protean-draw-others", ("host", Identity.Entity(host, EntityManager))), host);
        _sounds.Play(host, WGProteanSound.Draw);
        Log(ent, host, "drew out a lodged round");
    }
}
