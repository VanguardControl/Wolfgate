using Content.Server.StationRecords.Systems;
using Content.Shared._WG.JobCards;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.JobCards;

/// <summary>Puts the picked job card's icon on a character's station records. The title comes from CustomJobTitleRules.</summary>
public sealed partial class WGJobCardRecordsSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private StationRecordsSystem _records = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AfterGeneralRecordCreatedEvent>(OnGeneralRecordCreated);
    }

    private void OnGeneralRecordCreated(AfterGeneralRecordCreatedEvent ev)
    {
        if (WGJobCardRules.Picked(ev.Profile, ev.Record.JobPrototype, _prototype) is not { } card)
            return;

        ev.Record.JobIcon = card.Icon;
        _records.Synchronize(ev.Key);
    }
}
