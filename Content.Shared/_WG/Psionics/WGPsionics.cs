using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Psionics;

/// <summary>Constants the whole module shares.</summary>
public static class WGPsionics
{
    /// <summary>The field colour, which the interface keeps whatever a psion's own colour is.</summary>
    public static readonly Color FieldBlue = Color.FromHex("#6fb6ff");

    public static readonly Color FieldBlueDim = Color.FromHex("#1d3550");

    /// <summary>What a psion's colour is drawn in when something has gone wrong: debt, refusal.</summary>
    public static readonly Color Blood = Color.FromHex("#ff4d5e");

    /// <summary>
    /// The Undertow's visibility layer: only psion eyes see what sits on it. Kept here rather than as a new line in
    /// <c>VisibilityFlags</c>, which grows from the low bits up, and guarded by a test that fails if anything takes the same bit.
    /// </summary>
    public const int UndertowLayer = 1 << 14;

    /// <summary>The core powers the module itself has to know by name.</summary>
    public const string BeStill = "WGPsionicBeStill";

    public const string Overdraw = "WGPsionicOverdraw";

    /// <summary>Thermal Exchange. Putting down what it carries is free.</summary>
    public const string Exchange = "WGPsionicExchange";

    /// <summary>Slam. On somebody already lifted, the Lift is off its price.</summary>
    public const string Slam = "WGPsionicSlam";

    /// <summary>What Slam costs on somebody already lifted.</summary>
    public static int SlamPrice(WGPsionicPowerPrototype slam, IPrototypeManager proto)
    {
        return slam.Parent is { } lift && proto.TryIndex(lift, out var parent) ? Math.Max(0, slam.Cost - parent.Cost) : slam.Cost;
    }
}

/// <summary>Mastery ranks and the depths that come with each.</summary>
public static class WGPsionicRanks
{
    public const int Max = 6;

    /// <summary>The primary and secondary depth a rank carries.</summary>
    public static (int Primary, int Secondary) Depths(int rank)
    {
        return rank switch
        {
            <= 0 => (0, 0),
            1 => (1, 0),
            2 => (2, 0),
            3 => (2, 1),
            4 => (3, 1),
            5 => (3, 2),
            _ => (4, 2),
        };
    }

    /// <summary>The ranks that bring the choice of a discipline: the first, and the one where the secondary opens.</summary>
    public const int PrimaryRank = 1;

    public const int SecondaryRank = 3;

    /// <summary>Experience needed to stand a rank's trial, from the rank below.</summary>
    public static float Needed(int rank, float perRank)
    {
        return Math.Max(1, rank) * perRank;
    }
}

/// <summary>The arithmetic of Holds, kept free of the game so it can be tested alone.</summary>
public static class WGPsionicHolds
{
    public const int FullHex = 6;

    /// <summary>How many edges a psion can light: 1 for a latent, then 2, 3, 4 and all 6.</summary>
    public static int Capacity(int primaryDepth)
    {
        return primaryDepth switch
        {
            <= 0 => 1,
            1 => 2,
            2 => 3,
            3 => 4,
            _ => FullHex,
        };
    }

    /// <summary>Loudness as a psion feels it: the place's noise over how much of it the field lets them stand.</summary>
    public static float Felt(float loudness, float field)
    {
        return loudness / Math.Max(field, 0.01f);
    }

    /// <summary>Edges drawn per second while still. Nothing once it is as loud as <paramref name="ceiling"/>.</summary>
    public static float DrawRate(float felt, float field, float seconds, float ceiling, float multiplier = 1f)
    {
        if (seconds <= 0f || ceiling <= 0f || felt >= ceiling)
            return 0f;

        return Math.Max(field, 0f) * multiplier * (1f - felt / ceiling) / seconds;
    }

    /// <summary>Edges lost per second to noise. Nothing below <paramref name="floor"/>.</summary>
    public static float SlipRate(float felt, float seconds, float floor)
    {
        return seconds <= 0f || felt < floor ? 0f : felt / seconds;
    }

    /// <summary>How quiet a felt loudness counts as.</summary>
    public static WGPsionicQuiet Quiet(float felt, float ceiling, float floor)
    {
        if (felt <= 0.001f)
            return WGPsionicQuiet.Silent;

        if (felt < Math.Min(ceiling, floor))
            return WGPsionicQuiet.Quiet;

        return felt < Math.Max(ceiling, floor) ? WGPsionicQuiet.Murmur : WGPsionicQuiet.Loud;
    }

    /// <summary>
    /// Takes a cost out of what a psion holds, borrowing the rest if they may. Changes nothing and returns false if it
    /// can't be paid.
    /// </summary>
    public static bool TrySpend(ref int holds, ref int debt, int cost, bool overdraw, int maxDebt, out int borrowed)
    {
        borrowed = 0;
        if (cost <= 0)
            return true;

        if (holds >= cost)
        {
            holds -= cost;
            return true;
        }

        var missing = cost - holds;
        if (!overdraw || debt + missing > maxDebt)
            return false;

        holds = 0;
        debt += missing;
        borrowed = missing;
        return true;
    }

    /// <summary>One edge drawn. A borrowed edge is paid back before any new one lights.</summary>
    public static void Draw(ref int holds, ref int debt, int capacity)
    {
        if (debt > 0)
            debt--;
        else if (holds < capacity)
            holds++;
    }

    /// <summary>Whether another edge can be drawn at all.</summary>
    public static bool CanDraw(int holds, int debt, int capacity)
    {
        return debt > 0 || holds < capacity;
    }
}
