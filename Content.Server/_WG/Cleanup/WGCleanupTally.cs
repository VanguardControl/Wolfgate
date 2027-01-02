using System.Linq;

namespace Content.Server._WG.Cleanup;

/// <summary>Counts things by prototype for a log line that names the commonest.</summary>
public sealed class WGCleanupTally
{
    /// <summary>Most prototypes a line names.</summary>
    private const int Named = 12;

    private readonly Dictionary<string, int> _counts = new();

    public int Total { get; private set; }

    public void Add(string? prototype)
    {
        prototype ??= "no prototype";
        _counts[prototype] = _counts.GetValueOrDefault(prototype) + 1;
        Total++;
    }

    public void Clear()
    {
        _counts.Clear();
        Total = 0;
    }

    public override string ToString()
    {
        var named = _counts.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key).Take(Named).ToList();
        var line = string.Join(", ", named.Select(pair => $"{pair.Value} {pair.Key}"));
        return _counts.Count > Named
            ? $"{line} and {Total - named.Sum(pair => pair.Value)} of {_counts.Count - Named} other kinds"
            : line;
    }
}
