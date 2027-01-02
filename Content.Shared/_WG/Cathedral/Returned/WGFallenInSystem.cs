using System.Numerics;
using Content.Shared.Actions;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Cathedral.Returned;

/// <summary>On a player who has fallen in: their legs go with one of the Shard's lines until they press a key.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGFallenInComponent : Component
{
    /// <summary>Only players have it: nobody else's side may know of it.</summary>
    public override bool SendOnlyToOwner => true;

    /// <summary>The way they are walked now, as a share of their own walking pace.</summary>
    [DataField, AutoNetworkedField]
    public Vector2 Way;

    /// <summary>The line of the timetable they walk with, and how many seconds behind whoever has it.</summary>
    [ViewVariables]
    public int Line;

    [ViewVariables]
    public float Behind;

    /// <summary>Their legs move now.</summary>
    [ViewVariables]
    public bool Moving;
}

/// <summary>Fall in with whoever walks by, or step out.</summary>
public sealed partial class WGFallInActionEvent : InstantActionEvent;

/// <summary>Take the keeper's post that stands empty beside you, or leave it.</summary>
public sealed partial class WGTakePostActionEvent : InstantActionEvent;

/// <summary>Walks whoever has fallen in, on both sides, so that their own screen goes with them.</summary>
public sealed partial class WGFallenInSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private SharedMoverController _mover = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(SharedPhysicsSystem));
        SubscribeLocalEvent<WGFallenInComponent, ComponentShutdown>(OnShutdown);
    }

    /// <summary>Their legs stop with the file they were in.</summary>
    private void OnShutdown(Entity<WGFallenInComponent> ent, ref ComponentShutdown args)
    {
        if (!ent.Comp.Moving || TerminatingOrDeleted(ent))
            return;

        var ev = new SpriteMoveEvent(false);
        RaiseLocalEvent(ent, ref ev);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var all = EntityQueryEnumerator<WGFallenInComponent, InputMoverComponent>();
        while (all.MoveNext(out var uid, out var fallen, out var mover))
        {
            // Everybody else's body is only shown here.
            if (_net.IsClient && _players.LocalEntity != uid)
                continue;

            var moves = mover.CanMove && fallen.Way != Vector2.Zero && (mover.HeldMoveButtons & MoveButtons.AnyDirection) == MoveButtons.None;
            if (moves != fallen.Moving)
            {
                fallen.Moving = moves;
                var ev = new SpriteMoveEvent(moves);
                RaiseLocalEvent(uid, ref ev);
            }

            if (!moves)
                continue;

            mover.CurTickSprintMovement = Vector2.Zero;
            mover.CurTickWalkMovement = (-_mover.GetParentGridAngle(mover)).RotateVec(fallen.Way);
            mover.LastInputTick = _timing.CurTick;
            mover.LastInputSubTick = ushort.MaxValue;
        }
    }
}
