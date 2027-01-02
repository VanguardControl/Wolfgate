using Content.Shared._WG.Cathedral.Prisoners;
using Content.Shared.Doors;

namespace Content.Client._WG.Cathedral.Prisoners;

/// <summary>Leaves a cell's door shut until the server says who may open it.</summary>
public sealed partial class WGCellDoorSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCellDoorComponent, BeforeDoorOpenedEvent>(OnOpen);
    }

    private void OnOpen(Entity<WGCellDoorComponent> ent, ref BeforeDoorOpenedEvent args)
    {
        if (ent.Comp.Shut)
            args.Cancel();
    }
}
