using Content.Server.Atmos.Components;
using Content.Shared.Atmos;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AirtightSystem
{
    /// <summary>
    /// Changes which sides something airtight blocks, in its own frame. A Protean's patch blocks only the sides that are
    /// open to space, which change as the hull around it is broken or mended.
    /// </summary>
    public void WGSetBlockedDirections(Entity<AirtightComponent> ent, AtmosDirection directions)
    {
        var xform = Transform(ent);
        var current = (int) Rotate(directions, xform.LocalRotation);
        if (ent.Comp.InitialAirBlockedDirection == (int) directions && ent.Comp.CurrentAirBlockedDirection == current)
            return;

        ent.Comp.InitialAirBlockedDirection = (int) directions;
        ent.Comp.CurrentAirBlockedDirection = current;
        UpdatePosition(ent, xform);
        var ev = new AirtightChanged(ent, ent.Comp, true, ent.Comp.LastPosition);
        RaiseLocalEvent(ent, ref ev, true);
    }
}
