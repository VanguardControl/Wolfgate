using Robust.Shared.Utility;

namespace Content.Shared._WG.Cathedral.Land;

/// <summary>A heap of shoes. Which ones it has comes of where it stands.</summary>
[RegisterComponent]
public sealed partial class WGCathedralShoesComponent : Component
{
    /// <summary>The shoes there are, those that most people wear more than once.</summary>
    [DataField(required: true)]
    public List<ResPath> Kinds = new();

    /// <summary>What they all call their picture.</summary>
    [DataField]
    public string State = "icon";
}
