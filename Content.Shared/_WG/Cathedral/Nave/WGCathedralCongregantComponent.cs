using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Cathedral.Nave;

/// <summary>One of the congregation, seated in a pew, asleep while the hymn plays.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGCathedralCongregantComponent : Component
{
    /// <summary>What it may wake as where there is no Precentor to keep it.</summary>
    [DataField]
    public List<EntProtoId> Rises = new();
}
