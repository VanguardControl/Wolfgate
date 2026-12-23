using Content.Shared.ActionBlocker;
using Content.Shared.Movement.Events;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceDwarf;

/// <summary>A dwarf with its heels in: it can't walk until the job is done or it gives up.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGRootedComponent : Component;

/// <summary>Keeps a <see cref="WGRootedComponent"/> body where it stands.</summary>
public sealed partial class WGRootedSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRootedComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGRootedComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGRootedComponent, UpdateCanMoveEvent>(OnUpdateCanMove);
    }

    private void OnStartup(Entity<WGRootedComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnShutdown(Entity<WGRootedComponent> ent, ref ComponentShutdown args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnUpdateCanMove(Entity<WGRootedComponent> ent, ref UpdateCanMoveEvent args)
    {
        // It is still there while it is being taken off.
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }
}
