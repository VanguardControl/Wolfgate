using Content.Shared.NPC.Components;

namespace Content.Shared.NPC.Systems;

public sealed partial class NpcFactionSystem
{
    /// <summary>Undoes <see cref="IgnoreEntity"/>.</summary>
    public void WGStopIgnoring(Entity<FactionExceptionComponent?> ent, EntityUid target)
    {
        if (Resolve(ent, ref ent.Comp, false))
            ent.Comp.Ignored.Remove(target);
    }
}
