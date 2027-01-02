using Content.Server._WG.Cathedral.Hounds;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Popups;
using Content.Shared.Rotation;
using Robust.Server.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.People;

/// <summary>
/// What the stroke does with those who are down. One of the Shard's people who is unconscious dies with it, and whoever lies dead outdoors is seen
/// to at the first one that nobody looks: straight, and with the head toward the church.
/// </summary>
public sealed partial class WGLaidStraightSystem : EntitySystem
{
    /// <summary>Tiles a body may have been moved and still lie as it was left.</summary>
    private const float Stays = 0.4f;

    /// <summary>How a body is turned that has its head to the west, and to the east.</summary>
    private static readonly Angle West = Angle.FromDegrees(90), East = Angle.FromDegrees(270);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MapSystem _maps = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRoofSystem _roofs = default!;
    [Dependency] private SharedRotationVisualsSystem _rotation = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    private readonly List<(EntityUid Uid, MobStateComponent State)> _down = new();
    private double _t;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLaidStraightComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGLaidStraightComponent, MobStateChangedEvent>(OnState);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var t = WGCathedralBreath.At(_timing.CurTime);
        var rang = _t < WGCathedralBreath.Stroke && t >= WGCathedralBreath.Stroke;
        _t = t;
        if (!rang)
            return;

        StopTheirBreath();
        SeeToThem();
    }

    /// <summary>
    /// Whoever of the Shard's own is unconscious as the bell strikes doesn't breathe in again after it. By themselves they would lie there for
    /// minutes, or for good with nobody near. Those who are awake, or somebody's own, or where the song doesn't carry, are spared.
    /// </summary>
    public void StopTheirBreath()
    {
        _down.Clear();
        var down = EntityQueryEnumerator<WGWatcherComponent, MobStateComponent, TransformComponent>();
        while (down.MoveNext(out var uid, out _, out var state, out var xform))
        {
            if (_mobs.IsCritical(uid, state) && !HasComp<ActorComponent>(uid) && CompOrNull<WGHoundComponent>(uid)?.Mood != WGHoundMood.With
                && _world.OnWorld(xform.MapUid) && !_quiet.IsQuiet(uid))
                _down.Add((uid, state));
        }

        foreach (var (uid, state) in _down)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-breath-stops"), uid);
            _mobs.ChangeMobState(uid, MobState.Dead, state);
        }
    }

    /// <summary>Lays everybody straight who lies dead outdoors with nobody to see it.</summary>
    public void SeeToThem()
    {
        var bodies = EntityQueryEnumerator<HumanoidAppearanceComponent, MobStateComponent, TransformComponent>();
        while (bodies.MoveNext(out var uid, out _, out var state, out var xform))
        {
            if (xform.MapUid is not { } ground || xform.ParentUid != ground || !TryComp<WGCathedralLayerComponent>(ground, out var layer) || !layer.Ground
                || !_mobs.IsDead(uid, state) || IsLaid(uid) || CompOrNull<PullableComponent>(uid)?.BeingPulled == true
                || !TryComp<MapGridComponent>(ground, out var grid) || _quiet.IsQuiet(uid))
                continue;

            var tile = _maps.LocalToTile(ground, grid, xform.Coordinates);
            if (TryComp<RoofComponent>(ground, out var roof) && _roofs.IsRooved((ground, grid, roof), tile) || _eyes.On(uid))
                continue;

            _transform.SetCoordinates(uid, xform, _maps.GridTileToLocal(ground, grid, tile), Angle.Zero);
            var laid = EnsureComp<WGLaidStraightComponent>(uid);
            laid.At = xform.Coordinates;
            laid.Turned = _transform.GetWorldPosition(xform).X > layer.Centre.X ? West : East;
            _rotation.SetHorizontalAngle(uid, laid.Turned);
            Dirty(uid, laid);
        }
    }

    /// <summary>Whether somebody lies as they were left.</summary>
    private bool IsLaid(EntityUid uid)
    {
        return TryComp<WGLaidStraightComponent>(uid, out var laid) && _transform.InRange(Transform(uid).Coordinates, laid.At, Stays);
    }

    private void OnExamined(Entity<WGLaidStraightComponent> ent, ref ExaminedEvent args)
    {
        if (IsLaid(ent))
            args.PushMarkup(Loc.GetString("wg-cathedral-laid-straight"));
    }

    /// <summary>One who gets up lies as anybody does the next time.</summary>
    private void OnState(Entity<WGLaidStraightComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            return;

        _rotation.ResetHorizontalAngle(ent.Owner);
        RemCompDeferred<WGLaidStraightComponent>(ent);
    }
}
