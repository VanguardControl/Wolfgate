using System.Numerics;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Kinesis;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Afloat;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Psionics.Keystones;
using Content.Shared.Atmos.Components;
using Content.Shared.Damage;
using Content.Shared.Ghost;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Keystones;

/// <summary>
/// The Celestial Keystones. Tempest is a five-tile square of rain that warns, then strikes six times. King Tide is
/// one widening wave that shoves everything loose in front of the Esper, once. Walls and windows stop both.
/// </summary>
public sealed partial class WGPsionicCelestialSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicKinesisSystem _kinesis = default!;

    /// <summary>What stops both: walls, windows and closed doors. Bodies and tables do not.</summary>
    private const int BlockMask = (int) CollisionGroup.InteractImpassable;

    /// <summary>Slower than this, being thrown into something no longer hurts.</summary>
    private const float HurtSpeed = 3f;

    private readonly HashSet<EntityUid> _near = new();
    private readonly List<EntityUid> _caught = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicTidedComponent, StartCollideEvent>(OnTidedCollide);
        SubscribeLocalEvent<WGPsionicTidedComponent, ThrowDoHitEvent>(OnTidedStrike);
    }

    /// <summary>Tempest: the storm over the tile that was chosen, or a refusal if that is open space.</summary>
    public bool Tempest(WGPsionicCastArgs args, WGPsionicTempest effect)
    {
        if (args.Psion.Rank < effect.Rank)
            return Refuse(args, "wg-psionics-keystone-rank", ("rank", effect.Rank));

        var at = args.Coords;
        if (_transform.GetGrid(at) is { } grid && TryComp<MapGridComponent>(grid, out var map))
            at = _maps.GridTileToLocal(grid, map, _maps.CoordinatesToTile(grid, map, at));

        if (!at.IsValid(EntityManager))
            return false;

        var storm = SpawnAttachedTo(effect.Prototype, at);
        _transform.SetLocalRotation(storm, Angle.Zero);
        Paint(storm, args.Colour);
        var comp = EnsureComp<WGPsionicTempestComponent>(storm);
        comp.Psion = args.User;
        comp.Started = _timing.CurTime;
        comp.Strikes = new List<float>(effect.Strikes);
        comp.Damage = effect.Damage;
        comp.Half = effect.Half;
        comp.Knockdown = effect.Knockdown;
        return true;
    }

    /// <summary>King Tide: the wave from the Esper's feet towards the spot that was chosen.</summary>
    public bool KingTide(WGPsionicCastArgs args, WGPsionicKingTide effect)
    {
        if (args.Psion.Rank < effect.Rank)
            return Refuse(args, "wg-psionics-keystone-rank", ("rank", effect.Rank));

        var from = _transform.GetMapCoordinates(args.User);
        var to = _transform.ToMapCoordinates(args.Coords);
        var ahead = to.Position - from.Position;
        if (from.MapId != to.MapId || from.MapId == MapId.Nullspace || ahead.LengthSquared() < 0.04f)
            return Refuse(args, "wg-psionics-king-tide-no-way");

        var wave = Spawn(effect.Prototype, from);
        _transform.SetWorldRotation(wave, ahead.ToWorldAngle());
        Paint(wave, args.Colour);
        var comp = EnsureComp<WGPsionicKingTideComponent>(wave);
        comp.Psion = args.User;
        comp.Started = _timing.CurTime;
        comp.Seconds = effect.Seconds;
        comp.Speed = effect.Speed;
        comp.Distance = effect.Distance;
        comp.Knockdown = effect.Knockdown;
        comp.Collision = effect.Collision;
        return true;
    }

    private bool Refuse(WGPsionicCastArgs args, string loc, params (string, object)[] values)
    {
        args.Refusal = Loc.GetString(loc, values);
        return false;
    }

    private void Paint(EntityUid uid, Color colour)
    {
        var celestial = EnsureComp<WGPsionicCelestialComponent>(uid);
        celestial.Colour = colour;
        Dirty(uid, celestial);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var storms = EntityQueryEnumerator<WGPsionicTempestComponent>();
        while (storms.MoveNext(out var uid, out var storm))
        {
            while (storm.Next < storm.Strikes.Count && (now - storm.Started).TotalSeconds >= storm.Strikes[storm.Next])
            {
                storm.Next++;
                Strike((uid, storm), storm.Next == storm.Strikes.Count);
            }
        }

        var waves = EntityQueryEnumerator<WGPsionicKingTideComponent>();
        while (waves.MoveNext(out var uid, out var wave))
        {
            Sweep((uid, wave), (float) (now - wave.Started).TotalSeconds / Math.Max(0.1f, wave.Seconds));
        }
    }

    /// <summary>One strike: everyone under the rain, the Esper too, is hurt, and only the last hit knocks down.</summary>
    private void Strike(Entity<WGPsionicTempestComponent> ent, bool last)
    {
        var storm = ent.Comp;
        _audio.PlayPvs(storm.Sound, ent);
        var centre = _transform.GetMapCoordinates(ent);
        var into = _transform.GetInvWorldMatrix(ent);
        _near.Clear();
        _caught.Clear();
        _lookup.GetEntitiesInRange(centre.MapId, centre.Position, storm.Half * 1.5f, _near, LookupFlags.Dynamic | LookupFlags.Sundries);
        foreach (var near in _near)
        {
            if (HasComp<GhostComponent>(near) || HasComp<WGChamberOccupantComponent>(near)
                || !HasComp<MobStateComponent>(near) && !HasComp<FlammableComponent>(near))
                continue;

            var at = Vector2.Transform(_transform.GetWorldPosition(near), into);
            if (MathF.Abs(at.X) <= storm.Half && MathF.Abs(at.Y) <= storm.Half && Reaches(centre, near))
                _caught.Add(near);
        }

        foreach (var hit in _caught)
        {
            if (TryComp<FlammableComponent>(hit, out var fire) && fire.OnFire)
                _flammable.Extinguish(hit, fire);

            if (!HasComp<MobStateComponent>(hit))
                continue;

            _bodies.StormHit(hit, storm.Damage, Exists(storm.Psion) ? storm.Psion : null);
            if (last)
                _stun.TryKnockdown(hit, TimeSpan.FromSeconds(storm.Knockdown), true);
        }
    }

    /// <summary>The wave's front this far through its life: whatever it has newly passed is shoved, once.</summary>
    private void Sweep(Entity<WGPsionicKingTideComponent> ent, float life)
    {
        if (life <= 0f || life > 1f)
            return;

        var wave = ent.Comp;
        var origin = _transform.GetMapCoordinates(ent);
        var facing = _transform.GetWorldRotation(ent);
        var ahead = facing.ToWorldVec();
        var side = new Vector2(-ahead.Y, ahead.X);
        _near.Clear();
        _caught.Clear();
        _lookup.GetEntitiesInRange(origin.MapId, origin.Position, WGPsionicTideShape.Front(life) + 0.5f, _near, LookupFlags.Dynamic | LookupFlags.Sundries);
        foreach (var near in _near)
        {
            if (near == wave.Psion || wave.Struck.Contains(near) || !Loose(near))
                continue;

            var rel = _transform.GetWorldPosition(near) - origin.Position;
            if (WGPsionicTideShape.Passed(new Vector2(Vector2.Dot(rel, side), Vector2.Dot(rel, ahead)), life))
                _caught.Add(near);
        }

        foreach (var hit in _caught)
        {
            wave.Struck.Add(hit);
            if (Reaches(origin, hit))
                Shove(wave, hit, origin.Position, ahead);
        }
    }

    /// <summary>Whether something could be carried off by a wave: a body or loose item, not held, fixed, afloat or unreal.</summary>
    public bool Loose(EntityUid uid)
    {
        return TryComp<PhysicsComponent>(uid, out var body)
               && !HasComp<WGPsionicFloatingComponent>(uid)
               && body.BodyType is BodyType.Dynamic or BodyType.KinematicController
               && (body.CanCollide || HasComp<ItemComponent>(uid))
               && !HasComp<GhostComponent>(uid)
               && !HasComp<MapGridComponent>(uid)
               && !_container.IsEntityInContainer(uid);
    }

    private void Shove(WGPsionicKingTideComponent wave, EntityUid hit, Vector2 origin, Vector2 ahead)
    {
        if (_kinesis.Rooted(hit))
        {
            _popup.PopupEntity(Loc.GetString("wg-psionics-king-tide-held"), hit, hit, PopupType.Medium);
            return;
        }

        if (_kinesis.Topple(hit, TimeSpan.FromSeconds(wave.Knockdown)))
            return;

        if (TryComp<PullableComponent>(hit, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(hit, pullable);

        var away = _transform.GetWorldPosition(hit) - origin;
        var way = (away.LengthSquared() > 0.01f ? away.Normalized() : ahead) + ahead;
        if (HasComp<MobStateComponent>(hit))
        {
            var tided = EnsureComp<WGPsionicTidedComponent>(hit);
            tided.Psion = wave.Psion;
            tided.Until = _timing.CurTime + TimeSpan.FromSeconds(wave.Distance / wave.Speed + 0.5f);
            tided.Damage = wave.Collision;
            _stun.TryKnockdown(hit, TimeSpan.FromSeconds(wave.Knockdown), true);
            _popup.PopupEntity(Loc.GetString("wg-psionics-king-tide-hit"), hit, hit, PopupType.LargeCaution);
        }

        _throwing.TryThrow(hit, way.Normalized() * wave.Distance, wave.Speed, wave.Psion, pushbackRatio: 0f, recoil: false, playSound: false);
    }

    /// <summary>Thrown into something solid by the wave: blunt trauma, once.</summary>
    private void OnTidedCollide(Entity<WGPsionicTidedComponent> ent, ref StartCollideEvent args)
    {
        if (!args.OurFixture.Hard || !args.OtherFixture.Hard || args.OtherEntity == ent.Comp.Psion)
            return;

        if (_timing.CurTime > ent.Comp.Until || args.OurBody.LinearVelocity.Length() < HurtSpeed)
        {
            RemCompDeferred<WGPsionicTidedComponent>(ent);
            return;
        }

        var (damage, psion) = (ent.Comp.Damage, ent.Comp.Psion);
        ent.Comp.Until = TimeSpan.Zero;
        RemCompDeferred<WGPsionicTidedComponent>(ent);
        _damage.TryChangeDamage(ent.Owner, damage, origin: Exists(psion) ? psion : null, canSever: false);
        _audio.PlayPvs(ent.Comp.Sound, ent);
    }

    /// <summary>Thrown into somebody: it hurts them both, once, and both are down.</summary>
    private void OnTidedStrike(Entity<WGPsionicTidedComponent> ent, ref ThrowDoHitEvent args)
    {
        var (comp, other) = (ent.Comp, args.Target);
        if (comp.Strikes <= TimeSpan.Zero || _timing.CurTime > comp.Until || other == comp.Psion || !HasComp<MobStateComponent>(other))
            return;

        EntityUid? origin = Exists(comp.Psion) ? comp.Psion : null;
        comp.Until = TimeSpan.Zero;
        RemCompDeferred<WGPsionicTidedComponent>(ent);
        _damage.TryChangeDamage(ent.Owner, comp.Damage, origin: origin, canSever: false);
        _damage.TryChangeDamage(other, comp.Damage, origin: origin, canSever: false);
        if (!_kinesis.Rooted(other))
            _stun.TryKnockdown(other, comp.Strikes, true);
        _audio.PlayPvs(comp.Impact, other);
        if (TryComp<PhysicsComponent>(ent, out var body))
            _physics.SetLinearVelocity(ent, body.LinearVelocity * 0.2f, body: body);
    }

    /// <summary>Whether nothing solid stands between a point and something.</summary>
    private bool Reaches(MapCoordinates from, EntityUid to)
    {
        var delta = _transform.GetWorldPosition(to) - from.Position;
        var length = delta.Length();
        if (length < 0.05f)
            return true;

        foreach (var _ in _physics.IntersectRay(from.MapId, new CollisionRay(from.Position, delta / length, BlockMask), length, to))
        {
            return false;
        }

        return true;
    }
}

/// <summary>A Tempest over its square: who called it and when each strike lands.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicTempestComponent : Component
{
    [DataField]
    public EntityUid Psion;

    [DataField, AutoPausedField]
    public TimeSpan Started;

    /// <summary>Seconds after it began that each strike lands.</summary>
    [DataField]
    public List<float> Strikes = new();

    /// <summary>The next strike to land.</summary>
    [DataField]
    public int Next;

    [DataField]
    public DamageSpecifier Damage = new();

    /// <summary>Half the side of the square, in tiles.</summary>
    [DataField]
    public float Half = 2.5f;

    /// <summary>Seconds the last strike puts people down for.</summary>
    [DataField]
    public float Knockdown = 1.5f;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/Lightning/lightningshock.ogg");
}

/// <summary>A King Tide on its way out, and everything it has already shoved.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicKingTideComponent : Component
{
    [DataField]
    public EntityUid Psion;

    [DataField, AutoPausedField]
    public TimeSpan Started;

    [DataField]
    public float Seconds = 1.5f;

    [DataField]
    public float Speed = 14f;

    /// <summary>Tiles a shoved body is thrown.</summary>
    [DataField]
    public float Distance = 6f;

    [DataField]
    public float Knockdown = 2f;

    /// <summary>What hitting something solid on the way does.</summary>
    [DataField]
    public DamageSpecifier Collision = new();

    public HashSet<EntityUid> Struck = new();
}

/// <summary>Someone the King Tide is carrying: hitting something solid before it lets go hurts.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicTidedComponent : Component
{
    [DataField]
    public EntityUid Psion;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    [DataField]
    public DamageSpecifier Damage = new();

    [DataField]
    public SoundSpecifier Sound = new SoundCollectionSpecifier("MetalThud");

    /// <summary>How long somebody they are thrown into goes down for. Zero passes over people.</summary>
    [DataField]
    public TimeSpan Strikes;

    /// <summary>What hitting somebody sounds like.</summary>
    [DataField]
    public SoundSpecifier Impact = new SoundCollectionSpecifier("GenericHit");
}
