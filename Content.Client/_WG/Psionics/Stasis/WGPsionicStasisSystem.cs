using System.Numerics;
using Content.Client._Emberfall.Weapons.Ranged.Systems;
using Content.Client._RMC14.Weapons.Ranged.Prediction;
using Content.Shared._Emberfall.Weapons.Ranged;
using Content.Shared._RMC14.Weapons.Ranged.Prediction;
using Content.Shared._WG.Psionics.Stasis;
using Content.Shared.CCVar;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Client._WG.Psionics.Stasis;

/// <summary>Stasis on the client: halts a predicted round at a field and draws the fields.</summary>
public sealed partial class WGPsionicStasisSystem : SharedWGPsionicStasisSystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private WGPsionicStasisOverlay _world = default!;
    private WGPsionicHeldOverlay _held = default!;
    private readonly List<WGPsionicStasisField> _fields = new();
    private readonly List<(EntityUid Uid, WGPsionicStasisField Field, MapCoordinates At, Vector2 Velocity)> _entering = new();

    public override void Initialize()
    {
        base.Initialize();
        // After a shot leaves the gun, before the copies' own hit check and before physics moves them.
        UpdatesAfter.Add(typeof(SharedGunSystem));
        UpdatesAfter.Add(typeof(TracerSystem));
        UpdatesBefore.Add(typeof(GunPredictionSystem));
        UpdatesBefore.Add(typeof(SharedPhysicsSystem));
        _world = new WGPsionicStasisOverlay();
        _held = new WGPsionicHeldOverlay();
        _overlays.AddOverlay(_world);
        _overlays.AddOverlay(_held);
        Subs.CVar(_cfg, CCVars.ReducedMotion, reduced =>
        {
            _world.Still = reduced;
            _held.Still = reduced;
        }, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_world);
        _overlays.RemoveOverlay(_held);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!Timing.IsFirstTimePredicted)
            return;

        SweepCopies();
        RestTracers();
    }

    /// <summary>
    /// Halts the shooter's own copies where they cross into a field, by the server's own rule. The copy hangs there
    /// until the server answers and the real round takes its place.
    /// </summary>
    private void SweepCopies()
    {
        CollectFields(_fields);
        if (_fields.Count == 0)
            return;

        var dt = (float) Timing.TickPeriod.TotalSeconds;
        _entering.Clear();
        var query = EntityQueryEnumerator<PredictedProjectileClientComponent, ProjectileComponent, PhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var predicted, out var projectile, out var body, out var xform))
        {
            if (predicted.Hit || projectile.ProjectileSpent || IsCaught(uid) || xform.MapID == MapId.Nullspace)
                continue;

            var velocity = Physics.GetMapLinearVelocity(uid, body, xform);
            if (velocity.LengthSquared() < 0.01f)
                continue;

            var at = Xforms.GetMapCoordinates(uid, xform);
            if (FirstField(_fields, at, velocity, dt, projectile.Shooter, false, Reach(uid, xform, velocity)) is { } hit)
                _entering.Add((uid, hit.Field, hit.At, velocity));
        }

        foreach (var (uid, field, at, velocity) in _entering)
        {
            Halt(uid, field, at, velocity);
        }

        _entering.Clear();
    }

    /// <summary>Hangs a predicted copy in the air at a field. A Catch takes only the first.</summary>
    private void Halt(EntityUid round, WGPsionicStasisField field, MapCoordinates at, Vector2 velocity)
    {
        if (field.Kind == WGPsionicStasisFieldKind.Catch)
        {
            if (!TryComp<WGPsionicCatchComponent>(field.Uid, out var catcher) || catcher.Until <= Timing.CurTime)
                return;

            // Not dirtied: the server takes the component away once it has caught the real round.
            catcher.Until = Timing.CurTime;
        }

        var caught = EnsureComp<WGPsionicCaughtComponent>(round);
        caught.Colour = field.Colour;
        caught.Velocity = velocity;
        Xforms.SetMapCoordinates(round, Settle(field, at, velocity, round.Id));
        if (TryComp<PhysicsComponent>(round, out var body))
            Physics.SetLinearVelocity(round, Vector2.Zero, body: body);
    }

    /// <summary>A round hanging in the air trails nothing; its tracer starts afresh when it is let go.</summary>
    private void RestTracers()
    {
        var query = EntityQueryEnumerator<WGPsionicCaughtComponent, TracerComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var tracer, out var xform))
        {
            if (tracer.Data.PositionHistory is not { } trail)
                continue;

            trail.Clear();
            trail.Add(Xforms.GetWorldPosition(xform));
            tracer.Data.EndTime = Timing.CurTime + TimeSpan.FromSeconds(tracer.Lifetime);
        }
    }

    protected override void ShotArrived(WGPsionicStasisField field, EntityUid round, ProjectileComponent projectile)
    {
        // A copy the sweep missed, such as one fired point blank, stops at the skin.
        if (HasComp<PredictedProjectileClientComponent>(round) && TryComp<PhysicsComponent>(round, out var body))
            Halt(round, field, Xforms.GetMapCoordinates(round), Physics.GetMapLinearVelocity(round, body));
    }
}
