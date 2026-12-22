using Robust.Shared.Prototypes;

namespace Content.Shared._WG.CaelEngineers;

/// <summary>What a job earns for rebuilding public stations with a repair device. The ID is the job's ID.</summary>
[Prototype("wgRepairPay")]
public sealed partial class WGRepairPayPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Thalers for each charge the repair device spends.</summary>
    [DataField(required: true)]
    public int PerCharge;

    /// <summary>The most a player can earn this way in any hour.</summary>
    [DataField(required: true)]
    public int HourlyCap;

    /// <summary>The stations that pay, by the ID of their POI or game map. Nothing else does.</summary>
    [DataField(required: true)]
    public HashSet<string> Stations = new();
}