using System.Linq;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>Who has spoken on each crew's channel of late, and when one more of them last answered. Pure, so it can be tested without a round.</summary>
public sealed class WGCrewVoices
{
    /// <summary>How many of a crew must speak, and within how long, before one more does, and the shortest wait from one such answer to the next.</summary>
    public const int Voices = 3;
    public static readonly TimeSpan Together = TimeSpan.FromSeconds(30), Again = TimeSpan.FromMinutes(10);

    private readonly Dictionary<string, List<(EntityUid Mob, TimeSpan At)>> _spoke = new();
    private readonly Dictionary<string, TimeSpan> _quiet = new();

    /// <summary>Notes that one of a crew has spoken. True once enough of them have for one more to answer.</summary>
    public bool Speak(string crew, EntityUid who, TimeSpan now)
    {
        if (!_spoke.TryGetValue(crew, out var spoke))
            _spoke[crew] = spoke = new List<(EntityUid Mob, TimeSpan At)>();

        spoke.RemoveAll(one => now - one.At > Together || one.Mob == who);
        spoke.Add((who, now));
        return spoke.Count >= Voices && now >= _quiet.GetValueOrDefault(crew);
    }

    /// <summary>One more of a crew answers now, and not again for a while. Gives those who had spoken.</summary>
    public List<EntityUid> Answer(string crew, TimeSpan now)
    {
        _quiet[crew] = now + Again;
        return _spoke.Remove(crew, out var spoke) ? spoke.Select(one => one.Mob).ToList() : new List<EntityUid>();
    }

    public void Clear()
    {
        _spoke.Clear();
        _quiet.Clear();
    }
}
