namespace Content.Server._WG.PersonalFiles;

/// <summary>Lets each key do something a number of times within a window of time.</summary>
public sealed class WGRateWindow<TKey>(int most, TimeSpan window) where TKey : notnull
{
    private readonly Dictionary<TKey, Queue<TimeSpan>> _taken = new();

    /// <summary>Takes one of the key's turns, or says that none is left.</summary>
    public bool TryTake(TKey key, TimeSpan now)
    {
        if (!_taken.TryGetValue(key, out var times))
            _taken[key] = times = new Queue<TimeSpan>();

        while (times.TryPeek(out var first) && now - first >= window)
        {
            times.Dequeue();
        }

        if (times.Count >= most)
            return false;

        times.Enqueue(now);
        return true;
    }

    public void Clear() => _taken.Clear();
}
