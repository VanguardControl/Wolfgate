using System.Linq;
using Content.Server._WG.Augments;
using Content.Server.Body.Components;

namespace Content.Server.Body.Systems;

public sealed partial class MetabolizerSystem
{
    /// <summary>
    /// Has an augmented organ metabolise as a plain one does, or not at all if that one doesn't, and notes what it did
    /// before.
    /// </summary>
    public void WgSetPlain(Entity<MetabolizerComponent> organ, MetabolizerComponent? plain, WGDormantOrganComponent before)
    {
        before.MetabolizerTypes = organ.Comp.MetabolizerTypes;
        before.MaxReagents = organ.Comp.MaxReagentsProcessable;
        before.MetabolismGroups = organ.Comp.MetabolismGroups;
        organ.Comp.MetabolizerTypes = plain?.MetabolizerTypes?.ToHashSet();
        organ.Comp.MaxReagentsProcessable = plain?.MaxReagentsProcessable ?? 0;
        organ.Comp.MetabolismGroups = plain?.MetabolismGroups?.ToList();
    }

    /// <summary>Has an augmented organ metabolise as it did before.</summary>
    public void WgSetAugmented(Entity<MetabolizerComponent> organ, WGDormantOrganComponent before)
    {
        organ.Comp.MetabolizerTypes = before.MetabolizerTypes;
        organ.Comp.MaxReagentsProcessable = before.MaxReagents;
        organ.Comp.MetabolismGroups = before.MetabolismGroups;
    }
}
