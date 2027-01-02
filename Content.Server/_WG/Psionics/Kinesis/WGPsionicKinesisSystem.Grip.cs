using System.Numerics;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared._WG.Modsuits.Modules;
using Content.Shared.Buckle.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Content.Shared._WG.Psionics.Lab;

namespace Content.Server._WG.Psionics.Kinesis;

public sealed partial class WGPsionicKinesisSystem
{
    /// <summary>A gripped object this much past the reach is let go.</summary>
    public const float GripSlack = 1.5f;

    /// <summary>A flung object flies this much faster than it was swung, within these limits, for this long.</summary>
    private const float FlingGain = 1.5f;
    private const float FlingSlowest = 6f;
    private const float FlingFastest = 16f;
    private const float FlingSeconds = 0.6f;

    /// <summary>Kilograms times speed: a ten-kilo crate is moved at a tenth of this.</summary>
    private const float MassSpeed = 60f;
    private const float SlowestCarry = 1.5f;
    private const float PersonCarry = 3f;

    private static readonly SoundSpecifier FlungHit = new SoundCollectionSpecifier("GenericHit");

    private void InitializeGrip()
    {
        SubscribeLocalEvent<WGPsionicGripperComponent, WGPsionicEntityWorldActionEvent>(OnGripAgain,
            before: new[] { typeof(WGPsionicsSystem) });
        SubscribeNetworkEvent<WGPsionicGripCursorEvent>(OnCursor);
        SubscribeNetworkEvent<WGPsionicGripReleaseEvent>(OnRelease);
        SubscribeLocalEvent<WGPsionicFlungComponent, ThrowDoHitEvent>(OnFlungHit);
        SubscribeLocalEvent<WGPsionicFlungComponent, StopThrowEvent>(OnFlungStop);
    }

    /// <summary>Grip used again while holding something lets it go, for nothing.</summary>
    private void OnGripAgain(Entity<WGPsionicGripperComponent> ent, ref WGPsionicEntityWorldActionEvent args)
    {
        if (args.Handled || args.Power != GripPower)
            return;

        ReleaseGrip(ent, true);
        args.Handled = true;
    }

    private void OnCursor(WGPsionicGripCursorEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user
            || !TryComp<WGPsionicGripperComponent>(user, out var gripper))
            return;

        var cursor = _transform.ToMapCoordinates(GetCoordinates(msg.Cursor), logError: false);
        if (cursor.MapId == MapId.Nullspace || !float.IsFinite(cursor.Position.X) || !float.IsFinite(cursor.Position.Y))
            return;

        gripper.Cursor = cursor;
    }

    private void OnRelease(WGPsionicGripReleaseEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } user)
            ReleaseGrip(user, true);
    }

    /// <summary>Why this psion can't grip this, as a Fluent key, or null if they can.</summary>
    public string? CannotGrip(EntityUid user, EntityUid target, int depth, WGPsionicGrip grip)
    {
        if (target == user
            || TerminatingOrDeleted(target)
            || _container.IsEntityInContainer(target)
            || HasComp<WGPsionicGrippedComponent>(target)
            || HasComp<ModKinesisHeldComponent>(target)
            || !TryComp<PhysicsComponent>(target, out var body))
            return "wg-psionics-kinesis-grip-nothing";

        if (Transform(target).Anchored || body.BodyType == BodyType.Static
            || TryComp<BuckleComponent>(target, out var buckle) && buckle.Buckled)
            return "wg-psionics-kinesis-grip-anchored";

        var person = HasComp<MobStateComponent>(target);
        if (person && !_bodies.IsLying(target))
            return "wg-psionics-kinesis-grip-person";

        if (!person && body.BodyType != BodyType.Dynamic)
            return "wg-psionics-kinesis-grip-nothing";

        var limit = grip.MaxMass.Count == 0 ? 0f : grip.MaxMass[Math.Clamp(depth - 1, 0, grip.MaxMass.Count - 1)];
        if (!person && body.Mass > limit)
            return "wg-psionics-kinesis-grip-heavy";

        return null;
    }

    /// <summary>Grip: takes hold of a loose object and keeps it at the psion's cursor while the focus lasts.</summary>
    public bool Grip(WGPsionicCastArgs args, WGPsionicGrip grip)
    {
        var user = args.User;
        if (args.Target is not { } target)
            return Refuse(args, "wg-psionics-kinesis-grip-nothing");

        if (CannotGrip(user, target, args.Psion.PrimaryDepth, grip) is { } why)
            return Refuse(args, why, ("target", target));

        StopBeingPulled(target);
        _focus.Begin(user, args.Power.ID, target, TimeSpan.FromMinutes(30), true, grip.Range + GripSlack, drain: grip.Drain);

        var gripper = EnsureComp<WGPsionicGripperComponent>(user);
        gripper.Held = target;
        gripper.Cursor = _transform.GetMapCoordinates(target);
        gripper.Range = grip.Range;
        gripper.MaxSpeed = grip.MaxSpeed;
        gripper.ThrowThreshold = grip.ThrowThreshold;
        gripper.ImpactBase = grip.ImpactBase;
        gripper.ImpactPerRoot = grip.ImpactPerRoot;
        gripper.ImpactMax = grip.ImpactMax;
        Dirty(user, gripper);

        var gripped = EnsureComp<WGPsionicGrippedComponent>(target);
        gripped.Psion = user;
        gripped.Colour = args.Colour;
        Dirty(target, gripped);
        Show(target, WGPsionicKinesisMoment.Grip, args.Colour);

        if (TryComp<PhysicsComponent>(target, out var body))
            _physics.SetBodyStatus(target, body, BodyStatus.InAir);

        SetGripToggle(args.Psion, true);
        return true;
    }

    /// <summary>What this psion grips, if anything.</summary>
    public EntityUid? Gripping(EntityUid psion)
    {
        return TryComp<WGPsionicGripperComponent>(psion, out var gripper) ? gripper.Held : null;
    }

    /// <summary>How fast Grip can move something: slower the heavier it is, though a body is never left crawling.</summary>
    public float CarrySpeed(EntityUid held, float mass, float most)
    {
        var slowest = HasComp<MobStateComponent>(held) ? PersonCarry : SlowestCarry;
        return Math.Clamp(MassSpeed / MathF.Max(mass, 0.1f), slowest, most);
    }

    /// <summary>Whether Grip can keep what it has: a person who gets back on their feet slips out of it.</summary>
    public bool CanKeep(EntityUid held)
    {
        return !HasComp<MobStateComponent>(held) || _bodies.IsLying(held) && !HasComp<WGChamberOccupantComponent>(held);
    }

    /// <summary>Lets go of whatever the psion grips. An object that was moving is flung; a person is set down.</summary>
    public void ReleaseGrip(EntityUid psion, bool fling)
    {
        if (!TryComp<WGPsionicGripperComponent>(psion, out var gripper))
            return;

        var held = gripper.Held;
        RemComp<WGPsionicGripperComponent>(psion);
        if (TryComp<WGPsionComponent>(psion, out var psionComp))
            SetGripToggle(psionComp, false);

        if (_focus.IsFocused(psion, GripPower))
            _focus.End(psion);

        if (held is not { } item || TerminatingOrDeleted(item))
            return;

        if (TryComp<WGPsionicGrippedComponent>(item, out var gripped))
        {
            var colour = gripped.Colour;
            RemComp<WGPsionicGrippedComponent>(item);
            Show(item, WGPsionicKinesisMoment.GripEnd, colour);
        }

        if (!TryComp<PhysicsComponent>(item, out var body))
            return;

        var velocity = body.LinearVelocity;
        var speed = velocity.Length();
        if (HasComp<MobStateComponent>(item))
        {
            _physics.SetLinearVelocity(item, Vector2.Zero, body: body);
        }
        else if (fling)
        {
            var fastest = CarrySpeed(item, body.Mass, gripper.MaxSpeed);
            if (speed >= MathF.Min(gripper.ThrowThreshold, fastest * 0.6f))
            {
                Fling(psion, item, body, velocity / speed, Math.Clamp(speed * FlingGain, FlingSlowest, FlingFastest),
                    Impact(body.Mass, speed / fastest, gripper));
                return;
            }
        }

        _physics.SetBodyStatus(item, body, BodyStatus.OnGround);
    }

    /// <summary>Puts down what nobody grips any more.</summary>
    public void SetDown(EntityUid held)
    {
        RemComp<WGPsionicGrippedComponent>(held);
        if (TryComp<PhysicsComponent>(held, out var body))
            _physics.SetBodyStatus(held, body, BodyStatus.OnGround);
    }

    /// <summary>Throws an object the way it was swung.</summary>
    private void Fling(EntityUid psion, EntityUid item, PhysicsComponent body, Vector2 way, float speed, float damage)
    {
        var flung = EnsureComp<WGPsionicFlungComponent>(item);
        flung.Psion = psion;
        flung.Damage = damage;
        _physics.SetLinearVelocity(item, Vector2.Zero, body: body);
        _throwing.TryThrow(item, way * speed * FlingSeconds, speed, psion, pushbackRatio: 0f, recoil: false);
    }

    /// <summary>
    /// Blunt damage for something of this mass, given how hard it was swung: 1 is as fast as Grip can move that weight.
    /// Heavy things are slow, so their own speed would hide their weight.
    /// </summary>
    public static float Impact(float mass, float swing, WGPsionicGripperComponent gripper)
    {
        var full = gripper.ImpactBase + gripper.ImpactPerRoot * MathF.Sqrt(MathF.Max(mass, 0f));
        return MathF.Min(gripper.ImpactMax, full * Math.Clamp(swing, 0.5f, 1f));
    }

    private void OnFlungHit(Entity<WGPsionicFlungComponent> ent, ref ThrowDoHitEvent args)
    {
        if (args.Target == ent.Comp.Psion || !HasComp<MobStateComponent>(args.Target))
            return;

        Hurt(args.Target, ent.Comp.Damage, ent.Comp.Psion, ent);
        _audio.PlayPvs(FlungHit, args.Target);
        RemComp<WGPsionicFlungComponent>(ent);
        if (TryComp<PhysicsComponent>(ent, out var body))
            _physics.SetLinearVelocity(ent, body.LinearVelocity * -0.15f, body: body);
    }

    private void OnFlungStop(Entity<WGPsionicFlungComponent> ent, ref StopThrowEvent args)
    {
        RemComp<WGPsionicFlungComponent>(ent);
    }

    private void SetGripToggle(WGPsionComponent psion, bool on)
    {
        if (psion.Actions.TryGetValue(GripPower, out var action))
            _actions.SetToggled(action, on);
    }
}
