using Content.Shared.ActionBlocker;
using Content.Shared.Movement.Events;

namespace Content.Shared._WG.Cathedral.Returned;

/// <summary>Holds whoever keeps time still on the stroke, on both sides, so that nobody's own screen moves without them.</summary>
public sealed partial class WGKeepsTimeSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGKeepsTimeComponent, UpdateCanMoveEvent>(OnCanMove);
        SubscribeLocalEvent<WGKeepsTimeComponent, AfterAutoHandleStateEvent>((Entity<WGKeepsTimeComponent> ent, ref AfterAutoHandleStateEvent _) => _blocker.UpdateCanMove(ent));
        SubscribeLocalEvent<WGKeepsTimeComponent, ComponentShutdown>((Entity<WGKeepsTimeComponent> ent, ref ComponentShutdown _) => _blocker.UpdateCanMove(ent));
    }

    /// <summary>Holds somebody still, or lets them go.</summary>
    public void Hold(Entity<WGKeepsTimeComponent> ent, bool held)
    {
        if (ent.Comp.Held == held)
            return;

        ent.Comp.Held = held;
        Dirty(ent);
        _blocker.UpdateCanMove(ent);
    }

    private void OnCanMove(Entity<WGKeepsTimeComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp is { Held: true, LifeStage: <= ComponentLifeStage.Running })
            args.Cancel();
    }
}
