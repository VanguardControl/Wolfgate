using Content.Shared._WG.Psionics.Kinesis;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Controllers;

namespace Content.Server._WG.Psionics.Kinesis;

/// <summary>Steers each gripped object towards its psion's cursor, within reach, slower the heavier it is.</summary>
public sealed partial class WGPsionicGripController : VirtualController
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private WGPsionicKinesisSystem _kinesis = default!;

    private readonly List<EntityUid> _lost = new();
    private readonly List<EntityUid> _loose = new();

    public override void UpdateBeforeSolve(bool prediction, float frameTime)
    {
        base.UpdateBeforeSolve(prediction, frameTime);
        _lost.Clear();
        var query = EntityQueryEnumerator<WGPsionicGripperComponent>();
        while (query.MoveNext(out var user, out var gripper))
        {
            if (gripper.Held is not { } held
                || TerminatingOrDeleted(held)
                || Transform(held).Anchored
                || !TryComp<PhysicsComponent>(held, out var body)
                || _container.IsEntityInContainer(held)
                || !_kinesis.CanKeep(held))
            {
                _lost.Add(user);
                continue;
            }

            var userPos = TransformSystem.GetMapCoordinates(user);
            var heldPos = TransformSystem.GetMapCoordinates(held);
            if (userPos.MapId != heldPos.MapId
                || (heldPos.Position - userPos.Position).Length() > gripper.Range + WGPsionicKinesisSystem.GripSlack)
            {
                _lost.Add(user);
                continue;
            }

            var goal = gripper.Cursor is { } cursor && cursor.MapId == userPos.MapId ? cursor.Position : heldPos.Position;
            var fromUser = goal - userPos.Position;
            if (fromUser.Length() > gripper.Range)
                goal = userPos.Position + fromUser.Normalized() * gripper.Range;

            var maxSpeed = _kinesis.CarrySpeed(held, body.Mass, gripper.MaxSpeed);
            var desired = (goal - heldPos.Position) * gripper.Gain;
            if (desired.Length() > maxSpeed)
                desired = desired.Normalized() * maxSpeed;

            PhysicsSystem.SetLinearVelocity(held, desired, body: body);
            PhysicsSystem.SetAngularVelocity(held, 0f, body: body);
        }

        foreach (var user in _lost)
        {
            _kinesis.ReleaseGrip(user, false);
        }

        // Out of a ship's or a zone's file, something can still hang there with nobody gripping it.
        _loose.Clear();
        var gripped = EntityQueryEnumerator<WGPsionicGrippedComponent>();
        while (gripped.MoveNext(out var uid, out var grip))
        {
            if (grip.Psion is not { } psion || _kinesis.Gripping(psion) != uid)
                _loose.Add(uid);
        }

        foreach (var uid in _loose)
        {
            _kinesis.SetDown(uid);
        }
    }
}
