using Content.Shared.Alert;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceCanine.Pack;

/// <summary>A body that can take a few people into its pack, each of whom agrees first.</summary>
[RegisterComponent, Access(typeof(WGPackSystem))]
public sealed partial class WGPackComponent : Component
{
    [DataField]
    public int MaxMembers = 3;

    /// <summary>The alert that asks someone to join.</summary>
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGPackAsk";

    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    /// <summary>Everyone in the pack, with the name they joined under.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, string> Members = new();
}

/// <summary>Someone in one pack or more, who can leave each of them.</summary>
[RegisterComponent, Access(typeof(WGPackSystem))]
public sealed partial class WGPackmateComponent : Component
{
    /// <summary>Whose packs these are, with the name each went by at the time.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, string> Packs = new();
}
