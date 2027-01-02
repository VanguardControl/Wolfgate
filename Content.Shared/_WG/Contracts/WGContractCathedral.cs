using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Contracts;

/// <summary>Work on the Monolithian Shard, posted as it begins to toll and taken down as it sinks.</summary>
public abstract partial class WGContractShard : WGContractObjective;

/// <summary>Whom a contract wants off the Shard.</summary>
public enum WGContractCaptiveKind : byte
{
    /// <summary>Somebody locked in the Cells.</summary>
    Prisoner,

    /// <summary>One of its own people, hiding in the crypts, who wants to leave.</summary>
    Dissenter,

    /// <summary>A player who has been locked in the Cells. It goes up as they are, and once for each of them.</summary>
    Player,

    /// <summary>A visitor who died there and was left behind, for a morgue. It goes up only if somebody was.</summary>
    Dead,
}

/// <summary>Bring somebody off the Shard to a contractor's station, alive unless they were already dead. They follow only the crew unless played.</summary>
public sealed partial class WGContractBringHome : WGContractShard
{
    [DataField(required: true)]
    public WGContractCaptiveKind Kind;

    /// <summary>What they are; nothing for a player or somebody's body, who are there already.</summary>
    [DataField]
    public EntProtoId? Mob;
}

/// <summary>Bring a photograph of one chapel's altar, taken on this rising, to the contractor's station.</summary>
public sealed partial class WGContractLikeness : WGContractShard
{
    /// <summary>Two of the same chapel: one as it is, and one as it is sung.</summary>
    [DataField]
    public bool Both;
}

/// <summary>Break or turn one chapel, with somebody of the crew there as it happens.</summary>
public sealed partial class WGContractSilence : WGContractShard;

/// <summary>Bring one of the Shard's relics to the contractor's station.</summary>
public sealed partial class WGContractRelic : WGContractShard
{
    /// <summary>Those it may ask for, one of which is picked from what is still there.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Relics = new();
}

/// <summary>Bring the recorder of a ship that was lost this round from the crypts to the contractor's station.</summary>
public sealed partial class WGContractRecorder : WGContractShard;

/// <summary>Lead so many of the Shard's people off it in procession.</summary>
public sealed partial class WGContractProcession : WGContractShard
{
    [DataField]
    public int Count = 10;

    /// <summary>What is lent for it, left at the board.</summary>
    [DataField]
    public EntProtoId Lent = "WGSultanIcon";
}

/// <summary>The Shard's people never had anybody of the crew for an enemy.</summary>
public sealed partial class WGContractBonusUnhunted : WGContractBonus;
