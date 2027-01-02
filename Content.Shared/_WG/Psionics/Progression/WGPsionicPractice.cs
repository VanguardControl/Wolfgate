using System.Linq;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Psionics.Progression;

/// <summary>Which powers have to be trained, and how what is left of the training is written down.</summary>
public static class WGPsionicPractice
{
    /// <summary>The most uses a power can be made to need.</summary>
    public const int Most = 20;

    /// <summary>
    /// Whether a power burns while it is new: one a discipline teaches, with a price of its own. A follow-up to a power
    /// that was already paid for is part of learning that one.
    /// </summary>
    public static bool Applies(WGPsionicPowerPrototype power, IPrototypeManager prototypes)
    {
        return power.Page == WGPsionicPage.Power && power.Discipline != null && power.Cost > 0
               && (power.Parent is not { } parent || !prototypes.TryIndex(parent, out var owner) || owner.Cost <= 0);
    }

    /// <summary>Untrained powers and the uses each still needs, as "ID=2,ID=3".</summary>
    public static string Write(IReadOnlyDictionary<ProtoId<WGPsionicPowerPrototype>, int> practice)
    {
        return string.Join(',', practice.Where(p => p.Value > 0).OrderBy(p => p.Key.Id, StringComparer.Ordinal).Select(p => $"{p.Key.Id}={p.Value}"));
    }

    /// <summary>Reads what <see cref="Write"/> wrote. Anything it can't make sense of counts as trained.</summary>
    public static Dictionary<ProtoId<WGPsionicPowerPrototype>, int> Read(string? text)
    {
        var practice = new Dictionary<ProtoId<WGPsionicPowerPrototype>, int>();
        foreach (var entry in (text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split('=');
            if (parts.Length == 2 && parts[0].Length > 0 && int.TryParse(parts[1], out var left) && left > 0)
                practice[parts[0]] = Math.Min(left, Most);
        }

        return practice;
    }
}
