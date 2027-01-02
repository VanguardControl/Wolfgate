using System.Runtime.CompilerServices;

namespace Content.Server._WG.Cathedral;

/// <summary>Spreads the looks of the Shard's systems over the ticks between them. Left alone, all of them fall on the same one.</summary>
public static class WGCathedralTurns
{
    /// <summary>When a system is to look next: once in every so long, at a moment of its own.</summary>
    public static TimeSpan Next(TimeSpan now, TimeSpan every, [CallerFilePath] string who = "")
    {
        var name = System.IO.Path.GetFileName(who.AsSpan());
        var sum = 0u;
        foreach (var letter in name)
        {
            sum = sum * 31 + letter;
        }

        var turn = every.Ticks * (sum % 997) / 997;
        return now + TimeSpan.FromTicks(every.Ticks - ((now.Ticks - turn) % every.Ticks + every.Ticks) % every.Ticks);
    }
}
