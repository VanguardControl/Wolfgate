using Content.Server.Shuttles.Components;
using Content.Shared.CCVar;
using Content.Shared.Movement.Events;
using Robust.Shared.Configuration;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Server._WG.Planets.Flight;

/// <summary>Gives a hull its airborne damping as it leaves the ground, where it otherwise keeps the ground's until it next moves.</summary>
// TileFrictionController only writes damping to a moving body. A hull stopped on a planet's ground keeps damping strong
// enough to cancel a whole step of thrust or torque, so one that climbs without moving sideways can never start moving.
public sealed partial class WGAirborneDampingSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private float _airDamping;
    private float _minDamping;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShuttleComponent, PhysicsBodyStatusChangedEvent>(OnStatusChanged);
        Subs.CVar(_cfg, CCVars.AirFriction, value => _airDamping = value, true);
        Subs.CVar(_cfg, CCVars.MinFriction, value => _minDamping = value, true);
    }

    private void OnStatusChanged(Entity<ShuttleComponent> ent, ref PhysicsBodyStatusChangedEvent args)
    {
        if (args.NewStatus != BodyStatus.InAir || !ent.Comp.Running)
            return;

        // The same figure the friction controller gives an airborne grid.
        var friction = new TileFrictionEvent(1f);
        RaiseLocalEvent(ent, ref friction);

        var damping = MathF.Max(_minDamping, _airDamping * friction.Modifier);
        _physics.SetLinearDamping(ent, args.PhysicsComponent, damping);
        _physics.SetAngularDamping(ent, args.PhysicsComponent, damping);
    }
}
