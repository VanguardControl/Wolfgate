using Content.Server._NF.CryoSleep;
using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.Shards;
using Content.Shared._WG.Psionics;

namespace Content.Server._WG.Psionics.Travel;

/// <summary>
/// An Esper's body leaves play for the cryo pod or the other server, or comes back out of a file. Whatever they keep up lets
/// go on both ends, as the other end of it doesn't come along and nothing would ever end it.
/// </summary>
public sealed partial class WGPsionicTravelSystem : EntitySystem
{
    [Dependency] private WGPsionicPersistenceSystem _persistence = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionComponent, CryosleepBeforeMindRemovedEvent>(OnLeaving);
        SubscribeLocalEvent<WGPsionComponent, WGShardBodyLoadedEvent>(OnLoaded);
    }

    private void OnLeaving(Entity<WGPsionComponent> ent, ref CryosleepBeforeMindRemovedEvent args)
    {
        LetGo(ent);
        _persistence.Save(ent);
    }

    private void OnLoaded(Entity<WGPsionComponent> ent, ref WGShardBodyLoadedEvent args)
    {
        LetGo(ent);
    }

    /// <summary>Ends everything an Esper keeps up, at once. What has its own time simply runs out.</summary>
    public void LetGo(EntityUid psion)
    {
        var ev = new WGPsionicLetGoEvent(psion);
        RaiseLocalEvent(psion, ref ev, true);
    }
}

/// <summary>
/// Raised on an Esper and broadcast: every power of theirs that only ends when they end it has to end now, and not at the end
/// of the tick, as their body may be written down in this one.
/// </summary>
[ByRefEvent]
public readonly record struct WGPsionicLetGoEvent(EntityUid Psion);
