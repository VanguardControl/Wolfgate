using Content.Server.Construction;
using Content.Shared.Containers.ItemSlots;

namespace Content.Server._WG.AsfWatch;

/// <summary>A desk with a slot for somebody's PDA, which stays theirs when the desk is taken apart.</summary>
[RegisterComponent]
public sealed partial class WGWatchCradleComponent : Component
{
    /// <summary>The item slot the PDA lies in.</summary>
    [DataField]
    public string Slot = "wgWatchDeskPda";
}

/// <summary>
/// Puts the PDA on the floor before the desk turns into a computer frame. Construction deletes the old entity with
/// everything in it but the board, and never raises the event that empties the slots of a dismantled machine.
/// </summary>
public sealed partial class WGWatchCradleSystem : EntitySystem
{
    [Dependency] private ItemSlotsSystem _slots = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGWatchCradleComponent, ConstructionChangeEntityEvent>(OnChangeEntity);
    }

    private void OnChangeEntity(Entity<WGWatchCradleComponent> ent, ref ConstructionChangeEntityEvent args)
    {
        // The new entity hears of the change as well, before it has any slots.
        if (args.Old == ent.Owner)
            _slots.TryEject(ent.Owner, ent.Comp.Slot, null, out _);
    }
}
