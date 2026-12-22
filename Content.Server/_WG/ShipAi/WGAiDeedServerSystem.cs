using Content.Server._WG.Cyborgs;
using Content.Shared._WG.ShipAi;
using Content.Shared.Roles;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.ShipAi;

/// <summary>Makes the deed card of a ship its own AI bought and keeps it in the AI's core.</summary>
public sealed partial class WGAiDeedServerSystem : EntitySystem
{
    private static readonly EntProtoId Card = "WGAiDeedCard";
    private static readonly ProtoId<JobPrototype> RecordJob = WGShipAiRules.Job;

    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private WGAiDeedSystem _deeds = default!;
    [Dependency] private WGBorgIdCardServerSystem _records = default!;

    /// <summary>
    /// The card for an AI's core, made the first time. It has a crew record of its own, the key the ship's lock knows it by.
    /// False for anyone who isn't an AI in a core.
    /// </summary>
    public bool TryIssue(EntityUid ai, out EntityUid card)
    {
        card = default;
        if (!_deeds.TryGetCore(ai, out var core))
            return false;

        if (_deeds.TryGetStored(core, out card))
            return true;

        _container.EnsureContainer<Container>(core, WGAiDeedSystem.ContainerId);
        if (!TrySpawnInContainer(Card, core, WGAiDeedSystem.ContainerId, out var made))
            return false;

        card = made.Value;
        _records.EnsureRecord(ai, card, RecordJob);
        return true;
    }
}
