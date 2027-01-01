using System.Linq;
using Content.Server._WG.Shards;
using Content.Shared.Popups;

namespace Content.Server._WG.Wolfden.Events;

/// <summary>An event that staff have set down for later.</summary>
/// <param name="Shard">Null for every zone with people in it by then.</param>
public sealed record WGDenPlannedEvent(Guid Id, WGDenEventPrototype Event, WGShard? Shard, TimeSpan At);

/// <summary>What gamemasters plan ahead, and what they say into a zone.</summary>
public sealed partial class WGDenEventSystem
{
    private readonly List<WGDenPlannedEvent> _planned = new();

    /// <summary>What is set down for later, until the server stops.</summary>
    public IReadOnlyList<WGDenPlannedEvent> Planned => _planned;

    public void Plan(WGDenEventPrototype one, WGShard? shard, TimeSpan after)
    {
        _planned.Add(new WGDenPlannedEvent(Guid.NewGuid(), one, shard, _timing.CurTime + after));
        _planned.Sort((a, b) => a.At.CompareTo(b.At));
    }

    /// <summary>False if it is over or was never planned.</summary>
    public bool Forget(Guid id) => _planned.RemoveAll(planned => planned.Id == id) > 0;

    /// <summary>Begins an event in a zone, or everywhere somebody is. Gives the number of zones it begins in.</summary>
    public int BeginIn(WGDenEventPrototype one, WGShard? shard)
    {
        return (shard != null ? new List<WGShard> { shard } : _shards.Shards.ToList()).Count(there => Begin(there, one));
    }

    public int CountPlayers(WGShard shard) => Players(shard).Count;

    /// <summary>When something happens in a zone by itself the next time, or null if nobody is there.</summary>
    public TimeSpan? NextIn(WGShard shard) => _next.TryGetValue(shard, out var due) ? due : null;

    /// <summary>Everybody in a zone hears words from nowhere. Gives how many they are.</summary>
    public int Say(WGShard shard, string words)
    {
        var players = Players(shard);
        foreach (var player in players)
        {
            _popup.PopupEntity(words, player.AttachedEntity!.Value, player.AttachedEntity.Value, PopupType.Large);
        }

        return players.Count;
    }

    private void BeginPlanned()
    {
        foreach (var planned in _planned.Where(planned => planned.At <= _timing.CurTime).ToList())
        {
            _planned.Remove(planned);
            var zones = BeginIn(planned.Event, planned.Shard);
            Log.Info($"The planned {planned.Event.ID} begins in {zones} zones.");
        }
    }
}
