using System.Linq;
using System.Numerics;
using Content.Server._WG.Psionics.Focus;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Keystones;
using Content.Server._WG.Shards;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared.Actions;
using Content.Shared.Buckle.Components;
using Content.Shared.Clothing;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Content.Shared._WG.Psionics.Lab;

namespace Content.Server._WG.Psionics.Kinesis;

/// <summary>
/// Kinesis, the weight of the deep: Grip, Pull, Wrest, Lift with its Slam and Throw, and Crush. Every throw goes
/// through <see cref="ThrowingSystem"/>, so walls still stop it.
/// </summary>
public sealed partial class WGPsionicKinesisSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicFocusSystem _focus = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;

    public static readonly ProtoId<WGPsionicPowerPrototype> GripPower = "WGPsionicGrip";
    public static readonly ProtoId<WGPsionicPowerPrototype> LiftPower = "WGPsionicLift";
    public static readonly ProtoId<WGPsionicPowerPrototype> CrushPower = "WGPsionicCrush";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    /// <summary>How long a downed body stays pinned after each beat of the Crush.</summary>
    private static readonly TimeSpan CrushPin = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan Beat = TimeSpan.FromSeconds(1);

    /// <summary>How far short of the psion a pulled body lands.</summary>
    private const float FeetOffset = 0.8f;

    private readonly List<(Entity<WGPsionicCrushedComponent> Target, EntityUid Psion, float Amount)> _beats = new();
    private readonly List<Entity<WGPsionicCrushedComponent>> _lost = new();
    private readonly List<Entity<WGPsionicSlammingComponent>> _slams = new();

    public override void Initialize()
    {
        base.Initialize();
        InitializeGrip();
        SubscribeLocalEvent<WGPsionicFocusEndedEvent>(OnFocusEnded);
        SubscribeLocalEvent<WGPsionicCastAttemptEvent>(OnCastAttempt);
        SubscribeLocalEvent<WGPsionicLiftedComponent, WGShardBodyLoadedEvent>(OnLiftedLoaded);
        SubscribeLocalEvent<WGPsionicCrushedComponent, WGShardBodyLoadedEvent>(OnCrushedLoaded);
    }

    /// <summary>
    /// A Slam lands on whoever is lifted, wherever it is aimed, and the Lift they are in is already paid for. On anybody
    /// else it does the lifting as well.
    /// </summary>
    private void OnCastAttempt(ref WGPsionicCastAttemptEvent args)
    {
        if (args.Cancelled || args.Power.ID != WGPsionics.Slam || Lifting(args.Psion) is not { } lifted)
            return;

        args.Target = lifted;
        args.Price = WGPsionics.SlamPrice(args.Power, _proto);
    }

    private void OnFocusEnded(ref WGPsionicFocusEndedEvent args)
    {
        if (args.Power == GripPower)
            ReleaseGrip(args.Psion, false);
        else if (args.Power == LiftPower && args.Target is { } lifted)
            LetDown(lifted, args.Psion);
        else if (args.Power == CrushPower && args.Target is { } crushed
                 && TryComp<WGPsionicCrushedComponent>(crushed, out var crush) && crush.Psion == args.Psion)
            EndCrush(crushed, crush);
    }

    /// <summary>A person, not the psion: something with a mob state.</summary>
    private bool IsPerson(EntityUid? target, EntityUid user, out EntityUid person)
    {
        person = target ?? EntityUid.Invalid;
        return target is { } t && t != user && HasComp<MobStateComponent>(t);
    }

    private bool Refuse(WGPsionicCastArgs args, string loc, params (string, object)[] values)
    {
        args.Refusal = Loc.GetString(loc, values);
        return false;
    }

    private void StopBeingPulled(EntityUid uid)
    {
        if (TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(uid, pullable);
    }

    private void Hurt(EntityUid target, float amount, EntityUid psion, EntityUid? tool = null)
    {
        if (amount <= 0f)
            return;

        var damage = new DamageSpecifier(_proto.Index(Blunt), FixedPoint2.New(amount));
        _damage.TryChangeDamage(target, damage, origin: psion, canSever: false, targetPart: TargetBodyPart.Torso,
            tool: tool);
    }

    /// <summary>Buckled, anchored or magbooted: held to the deck against a pull.</summary>
    public bool Resists(EntityUid uid)
    {
        return Rooted(uid) || Magbooted(uid);
    }

    /// <summary>Buckled or anchored: no wave moves them or puts them down.</summary>
    public bool Rooted(EntityUid uid)
    {
        return Transform(uid).Anchored || TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled;
    }

    /// <summary>Their boots are held to the deck, whatever the rest of them does.</summary>
    public bool Magbooted(EntityUid uid)
    {
        return _inventory.TryGetSlotEntity(uid, "shoes", out var shoes)
               && HasComp<MagbootsComponent>(shoes)
               && _toggle.IsActivated(shoes.Value);
    }

    /// <summary>A wave breaks over somebody in magboots: the boots stay where they are, and they go over. False without boots.</summary>
    public bool Topple(EntityUid uid, TimeSpan time)
    {
        if (!Magbooted(uid))
            return false;

        _stun.TryKnockdown(uid, time, true);
        _popup.PopupEntity(Loc.GetString("wg-psionics-surge-boots"), uid, uid, PopupType.LargeCaution);
        return true;
    }

    #region Pull

    /// <summary>Pull: yanks a person to the psion's feet, through the game's own throw, and knocks them down.</summary>
    public bool Pull(WGPsionicCastArgs args, TimeSpan knockdown, float speed)
    {
        if (!IsPerson(args.Target, args.User, out var target))
            return false;

        if (Resists(target))
            return Refuse(args, "wg-psionics-kinesis-resists", ("target", target));

        var from = _transform.GetMapCoordinates(target);
        var to = _transform.GetMapCoordinates(args.User);
        if (from.MapId != to.MapId)
            return false;

        StopBeingPulled(target);
        var away = from.Position - to.Position;
        if (away.Length() > FeetOffset + 0.4f)
        {
            var feet = to.Position + away.Normalized() * FeetOffset;
            var vector = feet - from.Position;
            _throwing.TryThrow(target, vector, speed, args.User, pushbackRatio: 0f, recoil: false, playSound: false, doSpin: false);
            var yanked = EnsureComp<WGPsionicYankedComponent>(target);
            yanked.Until = _timing.CurTime + TimeSpan.FromSeconds(vector.Length() / speed + 0.05f);
        }

        _stun.TryKnockdown(target, knockdown, true);
        Show(target, WGPsionicKinesisMoment.Pull, args.Colour, Way(from, to));
        _popup.PopupEntity(Loc.GetString("wg-psionics-kinesis-pulled"), target, target, PopupType.MediumCaution);
        return true;
    }

    #endregion

    #region Wrest

    /// <summary>The weapon in someone's hands, if any: a gun first, else a melee weapon that hits hard enough.</summary>
    public EntityUid? FindWeapon(EntityUid person, float meleeMinimum)
    {
        return FindWeapon(person, meleeMinimum, out _);
    }

    /// <summary>As the other, and which hand it is in.</summary>
    private EntityUid? FindWeapon(EntityUid person, float meleeMinimum, out HandLocation where)
    {
        where = HandLocation.Middle;
        if (!TryComp<HandsComponent>(person, out var hands))
            return null;

        EntityUid? melee = null;
        foreach (var hand in _hands.EnumerateHands(person, hands))
        {
            if (hand.HeldEntity is not { } held)
                continue;

            if (HasComp<VirtualItemComponent>(held) || HasComp<UnremoveableComponent>(held))
                continue;

            if (HasComp<GunComponent>(held))
            {
                where = hand.Location;
                return held;
            }

            if (melee == null && TryComp<MeleeWeaponComponent>(held, out var weapon) && weapon.Damage.GetTotal() >= meleeMinimum)
            {
                melee = held;
                where = hand.Location;
            }
        }

        return melee;
    }

    /// <summary>Wrest: one person's weapon to the psion's hand, or a spot's weapons to the psion's feet.</summary>
    public bool Wrest(WGPsionicCastArgs args, float radius, float meleeMinimum)
    {
        var user = args.User;
        if (args.Target is { } person && person != user && HasComp<HandsComponent>(person))
        {
            if (FindWeapon(person, meleeMinimum, out var hand) is not { } weapon || !_hands.TryDrop(person, weapon, checkActionBlocker: false))
                return Refuse(args, "wg-psionics-kinesis-unarmed", ("target", person));

            _hands.PickupOrDrop(user, weapon, checkActionBlocker: false);
            Show(person, WGPsionicKinesisMoment.Wrest, args.Colour, Way(person, user), hand);
            _popup.PopupEntity(Loc.GetString("wg-psionics-kinesis-wrested"), person, person, PopupType.MediumCaution);
            return true;
        }

        var spot = _transform.ToMapCoordinates(args.Coords);
        var count = args.Spent - 2;
        var armed = new List<(EntityUid Person, EntityUid Weapon, HandLocation Hand, float Distance)>();
        foreach (var other in _lookup.GetEntitiesInRange<HandsComponent>(spot, radius))
        {
            if (other.Owner == user || HasComp<WGChamberOccupantComponent>(other)
                || FindWeapon(other, meleeMinimum, out var hand) is not { } weapon)
                continue;

            var at = _transform.GetMapCoordinates(other);
            armed.Add((other, weapon, hand, (at.Position - spot.Position).LengthSquared()));
        }

        if (count <= 0 || armed.Count == 0)
            return Refuse(args, "wg-psionics-kinesis-unarmed-spot");

        var feet = _transform.GetMapCoordinates(user);
        var torn = 0;
        foreach (var (other, weapon, hand, _) in armed.OrderBy(a => a.Distance))
        {
            if (torn >= count)
                break;

            if (!_hands.TryDrop(other, weapon, checkActionBlocker: false))
                continue;

            // One sound for the cast, however many it disarms.
            Show(other, WGPsionicKinesisMoment.Wrest, args.Colour, Way(other, user), hand, quiet: torn > 0);
            torn++;
            _popup.PopupEntity(Loc.GetString("wg-psionics-kinesis-wrested"), other, other, PopupType.MediumCaution);
            var from = _transform.GetMapCoordinates(weapon);
            var away = from.Position - feet.Position;
            if (from.MapId != feet.MapId || away.Length() < FeetOffset)
                continue;

            var vector = feet.Position + away.Normalized() * (FeetOffset * 0.7f) - from.Position;
            _throwing.TryThrow(weapon, vector, 10f, user, pushbackRatio: 0f, recoil: false);
        }

        return torn > 0 || Refuse(args, "wg-psionics-kinesis-unarmed-spot");
    }

    #endregion

    #region Lift

    /// <summary>The person this psion is lifting, if any.</summary>
    public EntityUid? Lifting(EntityUid psion)
    {
        return TryComp<WGPsionicFocusComponent>(psion, out var focus) && focus.Power == LiftPower
               && focus.Target is { } target && HasComp<WGPsionicLiftedComponent>(target)
            ? target
            : null;
    }

    /// <summary>Lift: raises a person off the floor, helpless, held open through the focus.</summary>
    public bool Lift(WGPsionicCastArgs args, TimeSpan time, float range)
    {
        if (!IsPerson(args.Target, args.User, out var target)
            || HasComp<WGPsionicLiftedComponent>(target)
            || HasComp<WGPsionicCrushedComponent>(target))
            return false;

        StopBeingPulled(target);
        _focus.Begin(args.User, LiftPower, target, time, true, range);
        var lifted = EnsureComp<WGPsionicLiftedComponent>(target);
        lifted.Psion = args.User;
        lifted.Colour = args.Colour;
        Dirty(target, lifted);
        Show(target, WGPsionicKinesisMoment.Lift, args.Colour);
        _popup.PopupEntity(Loc.GetString("wg-psionics-kinesis-lifted"), target, target, PopupType.LargeCaution);
        return true;
    }

    /// <summary>Lets a lifted person down.</summary>
    public void LetDown(EntityUid target, EntityUid? psion = null)
    {
        if (!TryComp<WGPsionicLiftedComponent>(target, out var lifted) || psion != null && lifted.Psion != psion)
            return;

        var colour = lifted.Colour;
        RemComp<WGPsionicLiftedComponent>(target);
        Show(target, WGPsionicKinesisMoment.LiftEnd, colour);
    }

    /// <summary>Whoever held them up isn't where they come out.</summary>
    private void OnLiftedLoaded(Entity<WGPsionicLiftedComponent> ent, ref WGShardBodyLoadedEvent args)
    {
        LetDown(ent);
    }

    /// <summary>Nor is whoever was crushing them.</summary>
    private void OnCrushedLoaded(Entity<WGPsionicCrushedComponent> ent, ref WGShardBodyLoadedEvent args)
    {
        EndCrush(ent, ent.Comp);
    }

    /// <summary>Ends the Lift and hands back whom it held, refusing with a line if there was nobody.</summary>
    private bool TakeLifted(WGPsionicCastArgs args, out EntityUid target)
    {
        target = Lifting(args.User) ?? EntityUid.Invalid;
        if (!target.IsValid())
        {
            args.Refusal = Loc.GetString("wg-psionics-kinesis-no-lift");
            return false;
        }

        // The hold goes first, so what follows cuts straight in with no letting down between them.
        RemComp<WGPsionicLiftedComponent>(target);
        RemComp<WGPsionicSlammingComponent>(target);
        _focus.End(args.User);
        args.Target = target;
        args.Coords = Transform(target).Coordinates;
        return true;
    }

    /// <summary>Slam: the lifted person into the floor, hurt and knocked down. Anybody else is lifted first, and it comes down by itself.</summary>
    public bool Slam(WGPsionicCastArgs args, WGPsionicSlam slam)
    {
        if (Lifting(args.User) != null)
        {
            if (!TakeLifted(args, out var target))
                return false;

            Drop(target, args.User, args.Colour, slam.Damage, slam.Knockdown);
            return true;
        }

        if (args.Target is not { } standing)
            return Refuse(args, "wg-psionics-kinesis-slam-nobody");

        var delay = TimeSpan.FromSeconds(slam.Delay);
        if (!Lift(args, delay + Beat, slam.Range))
            return false;

        var coming = EnsureComp<WGPsionicSlammingComponent>(standing);
        coming.At = _timing.CurTime + delay;
        coming.Damage = slam.Damage;
        coming.Knockdown = slam.Knockdown;
        return true;
    }

    /// <summary>Somebody meets the floor.</summary>
    private void Drop(EntityUid target, EntityUid psion, Color colour, float damage, float knockdown)
    {
        var scale = _bodies.HasChrome(target) ? _cfg.GetCVar(WGPsionicsCVars.ChromeFactor) : 1f;
        Hurt(target, damage, psion);
        Show(target, WGPsionicKinesisMoment.Slam, colour);
        _stun.TryKnockdown(target, TimeSpan.FromSeconds(knockdown * scale), true);
    }

    /// <summary>Brings down whoever a Slam lifted, once they have hung there long enough, unless the Esper lost hold of them.</summary>
    private void UpdateSlams(TimeSpan now)
    {
        _slams.Clear();
        var slams = EntityQueryEnumerator<WGPsionicSlammingComponent>();
        while (slams.MoveNext(out var uid, out var slam))
        {
            if (now >= slam.At || !HasComp<WGPsionicLiftedComponent>(uid))
                _slams.Add((uid, slam));
        }

        foreach (var (target, slam) in _slams)
        {
            RemComp<WGPsionicSlammingComponent>(target);
            if (!TryComp<WGPsionicLiftedComponent>(target, out var lifted) || lifted.Psion is not { } psion)
                continue;

            var colour = lifted.Colour;
            RemComp<WGPsionicLiftedComponent>(target);
            _focus.End(psion);
            Drop(target, psion, colour, slam.Damage, slam.Knockdown);
        }
    }

    /// <summary>
    /// Throw: the lifted person thrown at a spot, through the game's own throw. They land flat. A wall hurts them, and
    /// somebody in the way hurts them both.
    /// </summary>
    public bool Throw(WGPsionicCastArgs args, WGPsionicThrow effect)
    {
        var spot = _transform.ToMapCoordinates(args.Coords);
        if (!TakeLifted(args, out var target))
            return false;

        var from = _transform.GetMapCoordinates(target);
        var vector = spot.Position - from.Position;
        if (spot.MapId != from.MapId || vector.LengthSquared() < 0.01f)
        {
            Show(target, WGPsionicKinesisMoment.LiftEnd, args.Colour);
            return true;
        }

        if (vector.Length() > effect.Distance)
            vector = vector.Normalized() * effect.Distance;

        var flight = TimeSpan.FromSeconds(vector.Length() / effect.Speed);
        var tided = EnsureComp<WGPsionicTidedComponent>(target);
        tided.Psion = args.User;
        tided.Until = _timing.CurTime + flight + TimeSpan.FromSeconds(0.3);
        tided.Damage = effect.Collision;
        tided.Strikes = TimeSpan.FromSeconds(effect.Knockdown);
        _stun.TryKnockdown(target, TimeSpan.FromSeconds(effect.Knockdown), true);
        _throwing.TryThrow(target, vector, effect.Speed, args.User, pushbackRatio: 0f, recoil: false, doSpin: false);
        EnsureComp<WGPsionicYankedComponent>(target).Until = _timing.CurTime + flight + TimeSpan.FromSeconds(0.05);
        Show(target, WGPsionicKinesisMoment.Throw, args.Colour, new Angle(vector));
        return true;
    }

    #endregion

    #region Crush

    /// <summary>Crush: pins a person flat under blunt damage that climbs each second the psion holds still.</summary>
    public bool Crush(WGPsionicCastArgs args, WGPsionicCrush crush)
    {
        if (!IsPerson(args.Target, args.User, out var target)
            || HasComp<WGPsionicCrushedComponent>(target)
            || HasComp<WGPsionicLiftedComponent>(target))
            return false;

        var time = args.Seconds(crush.Seconds);
        var now = _timing.CurTime;
        _focus.Begin(args.User, args.Power.ID, target, time, true, crush.Range, needsStill: true);
        var crushed = EnsureComp<WGPsionicCrushedComponent>(target);
        crushed.Psion = args.User;
        crushed.Colour = args.Colour;
        crushed.Started = now;
        crushed.Until = now + time;
        crushed.NextBeat = now + Beat;
        crushed.Beats = 0;
        crushed.Start = crush.Start;
        crushed.Step = crush.Step;
        crushed.Max = crush.Max;
        Dirty(target, crushed);
        _stun.TryKnockdown(target, CrushPin, true);
        Show(target, WGPsionicKinesisMoment.Crush, args.Colour);
        _popup.PopupEntity(Loc.GetString("wg-psionics-kinesis-crushed"), target, target, PopupType.LargeCaution);
        return true;
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        UpdateSlams(now);

        var yanked = EntityQueryEnumerator<WGPsionicYankedComponent, PhysicsComponent>();
        while (yanked.MoveNext(out var uid, out var yank, out var body))
        {
            if (now < yank.Until)
                continue;

            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
            RemCompDeferred<WGPsionicYankedComponent>(uid);
        }

        _beats.Clear();
        _lost.Clear();
        var crushed = EntityQueryEnumerator<WGPsionicCrushedComponent>();
        while (crushed.MoveNext(out var uid, out var crush))
        {
            // The focus ends it; this only catches one whose psion vanished without a word.
            if (now > crush.Until + Beat)
            {
                _lost.Add((uid, crush));
                continue;
            }

            if (now < crush.NextBeat || crush.Psion is not { } psion)
                continue;

            crush.NextBeat += Beat;
            crush.Beats++;
            _beats.Add(((uid, crush), psion, Math.Min(crush.Start + crush.Step * (crush.Beats - 1), crush.Max)));
        }

        foreach (var (target, psion, amount) in _beats)
        {
            Hurt(target, amount, psion);
            _stun.TryKnockdown(target, CrushPin, true);

            // The hurt itself can end it: then its end has already been shown.
            var crush = target.Comp;
            if (crush.Running)
            {
                Show(target, now + Beat / 2 < crush.Until ? WGPsionicKinesisMoment.Crush : WGPsionicKinesisMoment.CrushLast,
                    crush.Colour, step: crush.Beats);
            }
        }

        foreach (var (uid, crush) in _lost)
        {
            EndCrush(uid, crush);
        }
    }
}
