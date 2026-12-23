using Content.Shared._CE.ZLevels.Flight.Components;

namespace Content.Server._CE.ZLevels.Flight;

public sealed partial class CEZFlightSystem
{
    /// <summary>Something else holds the flyer up until then, so its wings cost it no stamina.</summary>
    public void WgHoldUp(Entity<CEZFlyerComponent?> flyer, TimeSpan until)
    {
        if (Resolve(flyer, ref flyer.Comp, false) && flyer.Comp.NextStaminaDrain < until)
            flyer.Comp.NextStaminaDrain = until;
    }
}