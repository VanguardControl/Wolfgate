using System.Numerics;
using Content.Server._WG.Psionics.Focus;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Keystones;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Keystones;

/// <summary>A psion holding the Lance: where it points, what it burns, and when it burns next.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicLancingComponent : Component
{
    /// <summary>The point it was aimed at, on the psion's map.</summary>
    [DataField]
    public Vector2 Target;

    [DataField]
    public float Range = 12f;

    [DataField]
    public float Interval = 0.25f;

    [DataField]
    public DamageSpecifier Damage = new();

    [DataField, AutoPausedField]
    public TimeSpan NextTick;

    /// <summary>What it sounds like while it is held.</summary>
    [ViewVariables]
    public EntityUid? Sound;
}

/// <summary>
/// The Lance: one wide beam of cold light from a psion to where they point, stopped by the first wall, window or closed
/// door, burning whatever stands in it for as long as they hold still.
/// </summary>
public sealed partial class WGPsionicLanceSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGPsionicFocusSystem _focus = default!;

    public const string Power = "WGPsionicLance";

    /// <summary>What stops the line: walls, windows and closed doors, which block interaction; bodies do not.</summary>
    private const int BlockMask = (int) CollisionGroup.InteractImpassable;

    /// <summary>How far from the line something can stand and still be in it.</summary>
    private const float Width = 0.35f;

    private const float Step = 0.4f;
    private const float RedrawSlack = 0.05f;

    private static readonly SoundSpecifier StartSound = new SoundPathSpecifier("/Audio/Weapons/Guns/Gunshots/laser_cannon.ogg");
    private static readonly SoundSpecifier HoldSound = new SoundPathSpecifier("/Audio/_WG/TractorBeam/tractorbeam_loop.ogg");

    private readonly HashSet<EntityUid> _near = new();
    private readonly HashSet<EntityUid> _hit = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicFocusEndedEvent>(OnFocusEnded);
        SubscribeLocalEvent<WGPsionicLancingComponent, WGPsionicWorldActionEvent>(OnUsedAgain,
            before: new[] { typeof(WGPsionicsSystem) });
    }

    /// <summary>The Lance used again while it is held lets it go, for nothing.</summary>
    private void OnUsedAgain(Entity<WGPsionicLancingComponent> ent, ref WGPsionicWorldActionEvent args)
    {
        if (args.Handled || args.Power.Id != Power)
            return;

        _focus.End(ent);
        _popup.PopupEntity(Loc.GetString("wg-psionics-lance-released"), ent, ent);
        args.Handled = true;
    }

    /// <summary>Starts the Lance from a cast, or lets it go if it is already held. False refunds the cast.</summary>
    public bool Begin(WGPsionicCastArgs args, float seconds, float range, float interval, DamageSpecifier damage)
    {
        var user = args.User;
        if (_focus.IsFocused(user, Power))
        {
            _focus.End(user);
            args.Refusal = Loc.GetString("wg-psionics-lance-released");
            return false;
        }

        var from = _transform.GetMapCoordinates(user);
        var target = _transform.ToMapCoordinates(args.Coords);
        if (target.MapId != from.MapId || (target.Position - from.Position).LengthSquared() < 0.01f)
        {
            args.Refusal = Loc.GetString("wg-psionics-lance-no-line");
            return false;
        }

        _focus.Begin(user, Power, null, TimeSpan.FromSeconds(seconds), needsSight: false, range: range, needsStill: true);
        var lance = EnsureComp<WGPsionicLancingComponent>(user);
        lance.Target = target.Position;
        lance.Range = range;
        lance.Interval = Math.Max(0.05f, interval);
        lance.Damage = damage;
        lance.NextTick = _timing.CurTime;

        var beam = EnsureComp<WGPsionicLanceBeamComponent>(user);
        beam.Colour = args.Colour;
        beam.End = Trace(user, lance, out _, out _, out _);
        Dirty(user, beam);
        SetToggle(user, true);
        _audio.PlayPvs(StartSound, user, AudioParams.Default.WithVolume(2f).WithPitchScale(0.8f));
        lance.Sound = _audio.PlayPvs(HoldSound, user, AudioParams.Default.WithVolume(-1f).WithPitchScale(1.5f).WithLoop(true))?.Entity;
        return true;
    }

    /// <summary>Whether this psion is holding the Lance now.</summary>
    public bool IsLancing(EntityUid uid)
    {
        return HasComp<WGPsionicLancingComponent>(uid);
    }

    private void OnFocusEnded(ref WGPsionicFocusEndedEvent args)
    {
        if (args.Power != Power)
            return;

        if (TryComp<WGPsionicLancingComponent>(args.Psion, out var lance))
            _audio.Stop(lance.Sound);

        RemComp<WGPsionicLancingComponent>(args.Psion);
        RemComp<WGPsionicLanceBeamComponent>(args.Psion);
        SetToggle(args.Psion, false);
    }

    private void SetToggle(EntityUid uid, bool on)
    {
        if (TryComp<WGPsionComponent>(uid, out var psion) && psion.Actions.TryGetValue(Power, out var action))
            _actions.SetToggled(action, on);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGPsionicLancingComponent, WGPsionicLanceBeamComponent>();
        while (query.MoveNext(out var uid, out var lance, out var beam))
        {
            if (now < lance.NextTick)
                continue;

            lance.NextTick = now + TimeSpan.FromSeconds(lance.Interval);
            Fire(uid, lance, beam);
        }
    }

    /// <summary>One pulse: traces the line again and burns everything standing in it.</summary>
    public void Fire(EntityUid uid, WGPsionicLancingComponent lance, WGPsionicLanceBeamComponent beam)
    {
        var end = Trace(uid, lance, out var map, out var from, out var dir);
        if ((end - beam.End).LengthSquared() > RedrawSlack * RedrawSlack)
        {
            beam.End = end;
            Dirty(uid, beam);
        }

        if (map == MapId.Nullspace)
            return;

        // Sample short of the end, so the reach never pokes through what stopped the line.
        var length = (end - from).Length() - Width;
        _hit.Clear();
        for (var d = Step * 0.5f; d < length + Step * 0.5f; d += Step)
        {
            _near.Clear();
            var point = from + dir * Math.Min(d, Math.Max(length, 0f));
            _lookup.GetEntitiesInRange(map, point, Width, _near, LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Sundries);
            foreach (var near in _near)
            {
                if (near != uid && HasComp<DamageableComponent>(near))
                    _hit.Add(near);
            }
        }

        foreach (var hit in _hit)
        {
            _damageable.TryChangeDamage(hit, lance.Damage, origin: uid);
        }
    }

    /// <summary>Where the line from the psion towards their mark ends: the mark, its reach, or the first thing that stops it.</summary>
    private Vector2 Trace(EntityUid uid, WGPsionicLancingComponent lance, out MapId map, out Vector2 from, out Vector2 dir)
    {
        var start = _transform.GetMapCoordinates(uid);
        map = start.MapId;
        from = start.Position;
        var delta = lance.Target - from;
        var length = Math.Min(delta.Length(), lance.Range);
        if (map == MapId.Nullspace || length < 0.01f)
        {
            dir = Vector2.Zero;
            return from;
        }

        dir = delta / delta.Length();
        var ray = new CollisionRay(from, dir, BlockMask);
        foreach (var hit in _physics.IntersectRay(map, ray, length, uid, true))
        {
            length = Math.Min(length, hit.Distance);
        }

        return from + dir * length;
    }
}
