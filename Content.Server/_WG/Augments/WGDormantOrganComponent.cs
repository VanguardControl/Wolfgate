using Content.Server.Body.Components;
using Content.Shared.Body.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Augments;

/// <summary>What a dormant organ did beyond the plain one whose work it does now.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGDormantOrganComponent : Component
{
    [ViewVariables]
    public HashSet<ProtoId<MetabolizerTypePrototype>>? MetabolizerTypes;

    [ViewVariables]
    public int MaxReagents;

    [ViewVariables]
    public List<MetabolismGroupEntry>? MetabolismGroups;

    /// <summary>Its share in clearing toxins, if it has one.</summary>
    [ViewVariables]
    public float? ClearanceFactor;
}
