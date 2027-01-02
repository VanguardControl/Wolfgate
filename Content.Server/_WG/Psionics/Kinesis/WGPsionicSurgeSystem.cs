using System.Numerics;
using Content.Server._WG.Psionics.Keystones;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Psionics.Stasis;
using Content.Shared.Camera;
using Content.Shared.Damage;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Kinesis;

/// <summary>
/// Surge and Ebb: a straight wave down the way ahead that flings back whoever and whatever is loose in it, and the same wave
/// drawn home, bringing them along. Walls, windows and closed doors stop it lane by lane, and nothing hides behind a crate.
/// </summary>
public sealed partial class WGPsionicSurgeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedCameraRecoilSystem _recoil = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private WGPsionicCelestialSystem _celestial = default!;
    [Dependency] private WGPsionicKinesisSystem _kinesis = default!;

    private const int BlockMask = (int) CollisionGroup.InteractImpassable;

    /// <summary>Aimed within this of straight along the deck, it goes straight along the deck.</summary>
    private static readonly Angle Straighten = Angle.FromDegrees(15);

    /// <summary>With less room than this ahead there is nowhere for it to go.</summary>
    private const float LeastRoom = 0.6f;

    /// <summary>How far short of the Esper an Ebb leaves things.</summary>
    private const float Feet = 0.9f;

    /// <summary>Tiles a step pushes the view of whoever it hits.</summary>
    private const float Kick = 1.2f;

    private readonly HashSet<EntityUid> _near = new();
    private readonly List<(EntityUid Uid, float Left, float Ahead)> _caught = new();

    /// <summary>Sends the wave from the Esper's feet towards the spot that was chosen.</summary>
    public bool Cast(WGPsionicCastArgs args, WGPsionicSurge effect)
    {
        var from = _transform.GetMapCoordinates(args.User);
        var to = _transform.ToMapCoordinates(args.Coords);
        var aim = to.Position - from.Position;
        if (from.MapId != to.MapId || from.MapId == MapId.Nullspace || aim.LengthSquared() < 0.04f
            || _containers.IsEntityInContainer(args.User))
            return Refuse(args);

        var ahead = Straight(args.User, aim.Normalized());
        var side = new Vector2(-ahead.Y, ahead.X);
        var left = Clear(from, side, WGPsionicSurgeShape.Half * 2f);
        var right = Clear(from, -side, WGPsionicSurgeShape.Half * 2f);
        var shift = WGPsionicSurgeShape.Shift(left, right);
        var reaches = new List<float>();
        var most = 0f;
        for (var lane = 0; lane < WGPsionicSurgeShape.Lanes; lane++)
        {
            var across = shift + WGPsionicSurgeShape.Middle(lane);
            var reach = across > left || -across > right
                ? 0f
                : Clear(from.Offset(side * across), ahead, effect.Length);
            reaches.Add(reach);
            most = MathF.Max(most, reach);
        }

        if (most < LeastRoom)
            return Refuse(args);

        var uid = Spawn(effect.Prototype, from.Offset(side * shift));
        _transform.SetWorldRotation(uid, ahead.ToWorldAngle());
        var wave = EnsureComp<WGPsionicSurgeComponent>(uid);
        wave.Ebb = effect.Ebb;
        wave.Reaches = reaches;
        wave.Length = effect.Length;
        wave.Speed = effect.Speed;
        wave.Colour = args.Colour;
        wave.Psion = args.User;
        wave.Near = effect.Near;
        wave.Far = effect.Far;
        wave.Throw = effect.Throw;
        wave.Knockdown = effect.Knockdown;
        wave.Collision = effect.Collision;
        Dirty(uid, wave);
        return true;
    }

    private bool Refuse(WGPsionicCastArgs args)
    {
        args.Refusal = Loc.GetString("wg-psionics-surge-no-way");
        return false;
    }

    /// <summary>The way that was aimed, or the way the deck runs if it is close to that.</summary>
    private Vector2 Straight(EntityUid user, Vector2 aim)
    {
        var deck = Transform(user).GridUid is { } grid ? _transform.GetWorldRotation(grid) : Angle.Zero;
        var local = aim.ToAngle() - deck;
        var nearest = new Angle(Math.Round(local.Theta / (Math.PI / 2)) * (Math.PI / 2));
        return Math.Abs((local - nearest).Theta) <= Straighten.Theta ? (nearest + deck).ToVec() : aim;
    }

    /// <summary>How far it is to the nearest thing built there, up to a limit.</summary>
    private float Clear(MapCoordinates from, Vector2 way, float limit)
    {
        foreach (var hit in _physics.IntersectRayWithPredicate(from.MapId, new CollisionRay(from.Position, way, BlockMask), limit,
                     uid => !TryComp<PhysicsComponent>(uid, out var body) || body.BodyType != BodyType.Static))
        {
            return hit.Distance;
        }

        return limit;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var waves = EntityQueryEnumerator<WGPsionicSurgeComponent>();
        while (waves.MoveNext(out var uid, out var wave))
        {
            var before = wave.Age * wave.Speed;
            wave.Age += frameTime;
            if (before <= wave.Length)
                Sweep((uid, wave), wave.Age * wave.Speed);
        }
    }

    /// <summary>Whatever the front has newly reached is flung, once.</summary>
    private void Sweep(Entity<WGPsionicSurgeComponent> ent, float run)
    {
        var wave = ent.Comp;
        var origin = _transform.GetMapCoordinates(ent);
        var ahead = _transform.GetWorldRotation(ent).ToWorldVec();
        var side = new Vector2(-ahead.Y, ahead.X);
        _near.Clear();
        _caught.Clear();
        _lookup.GetEntitiesInRange(origin.MapId, origin.Position, wave.Length + WGPsionicSurgeShape.Half, _near,
            LookupFlags.Dynamic | LookupFlags.Sundries);
        foreach (var near in _near)
        {
            if (near == wave.Psion || wave.Struck.Contains(near) || !_celestial.Loose(near)
                || HasComp<WGPsionicCaughtComponent>(near) || HasComp<WGChamberOccupantComponent>(near))
                continue;

            var rel = _transform.GetWorldPosition(near) - origin.Position;
            var (across, along) = (Vector2.Dot(rel, side), Vector2.Dot(rel, ahead));
            if (WGPsionicSurgeShape.Reached(wave, across, along, run))
                _caught.Add((near, across, along));
        }

        foreach (var (hit, across, along) in _caught)
        {
            wave.Struck.Add(hit);
            Fling(wave, hit, origin.Position, ahead, side, across, along);
        }
    }

    private void Fling(WGPsionicSurgeComponent wave, EntityUid hit, Vector2 origin, Vector2 ahead, Vector2 side, float across, float along)
    {
        if (_kinesis.Rooted(hit))
        {
            _popup.PopupEntity(Loc.GetString("wg-psionics-surge-held"), hit, hit, PopupType.Medium);
            return;
        }

        if (_kinesis.Topple(hit, TimeSpan.FromSeconds(wave.Knockdown)))
        {
            _recoil.KickCamera(hit, (wave.Ebb ? -ahead : ahead) * Kick);
            return;
        }

        if (TryComp<PullableComponent>(hit, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(hit, pullable);

        // Out along the wave, spreading a little. Home to the Esper's feet, gathering in.
        var way = wave.Ebb
            ? origin + ahead * Feet + side * across * 0.4f - (origin + ahead * along + side * across)
            : (ahead + side * across * 0.12f).Normalized() * (wave.Near + (wave.Far - wave.Near) * Math.Clamp(along / wave.Length, 0f, 1f));
        if (wave.Ebb && along <= Feet)
            way = Vector2.Zero;

        if (HasComp<MobStateComponent>(hit))
        {
            if (!wave.Ebb)
            {
                var tided = EnsureComp<WGPsionicTidedComponent>(hit);
                tided.Psion = wave.Psion;
                tided.Until = _timing.CurTime + TimeSpan.FromSeconds(way.Length() / wave.Throw + 0.3f);
                tided.Damage = wave.Collision;
            }

            _stun.TryKnockdown(hit, TimeSpan.FromSeconds(wave.Knockdown), true);
            _recoil.KickCamera(hit, (wave.Ebb ? -ahead : ahead) * Kick);
            _popup.PopupEntity(Loc.GetString(wave.Ebb ? "wg-psionics-ebb-hit" : "wg-psionics-surge-hit"), hit, hit, PopupType.LargeCaution);
        }

        if (way.LengthSquared() < 0.01f)
            return;

        _throwing.TryThrow(hit, way, wave.Throw, wave.Psion, pushbackRatio: 0f, recoil: false, playSound: false);
        var yanked = EnsureComp<WGPsionicYankedComponent>(hit);
        yanked.Until = _timing.CurTime + TimeSpan.FromSeconds(way.Length() / wave.Throw + 0.05f);
    }
}

/// <summary>Surge, and Ebb with <see cref="Ebb"/> set: a wave three tiles wide down the way ahead.</summary>
public sealed partial class WGPsionicSurge : WGPsionicEffect
{
    [DataField]
    public bool Ebb;

    [DataField]
    public EntProtoId Prototype = "WGPsionicSurgeWave";

    [DataField]
    public float Length = 8f;

    [DataField]
    public float Speed = 10f;

    /// <summary>Tiles it flings what is right in front of the Esper, and what is at the far end.</summary>
    [DataField]
    public float Near = 4f;

    [DataField]
    public float Far = 2f;

    [DataField]
    public float Throw = 10f;

    [DataField]
    public float Knockdown = 2f;

    /// <summary>What being flung into something solid does.</summary>
    [DataField]
    public DamageSpecifier Collision = new();

    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.EntMan.System<WGPsionicSurgeSystem>().Cast(args, this);
    }
}
