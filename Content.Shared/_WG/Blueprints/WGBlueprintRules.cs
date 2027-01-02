namespace Content.Shared._WG.Blueprints;

/// <summary>The sums behind hunts and prices, used by the server and shown by the console's window.</summary>
public static class WGBlueprintRules
{
    /// <summary>The most patterns in one request; the fee is the same for one as for all of them.</summary>
    public const int MaxPatterns = 4;

    /// <summary>From this fee or price up, Locate and Buy ask for a second press.</summary>
    public const int ConfirmFee = 15000;

    /// <summary>A site is searched in this many squares along each side.</summary>
    public const int SearchSide = 4;

    /// <summary>Squares of a site each powered decoding array rules out, and the most they rule out together.</summary>
    public const int RuledOutPerArray = 3;
    public const int MaxRuledOut = SearchSide * SearchSide * 3 / 4;

    /// <summary>What a shard and a Construct sell for, as a share of the fee per pattern of a full request.</summary>
    private const float ShardShare = 0.15f;
    private const float ConstructShare = 0.4f;

    /// <summary>Decode time multiplier: each array cuts a quarter of what is left, down to 40%.</summary>
    public static float DecodeScale(int arrays)
    {
        return MathF.Max(0.4f, MathF.Pow(0.75f, Math.Max(arrays, 0)));
    }

    /// <summary>How many squares of the site a number of decoding arrays rule out.</summary>
    public static int RuledOut(int arrays)
    {
        return Math.Clamp(arrays * RuledOutPerArray, 0, MaxRuledOut);
    }

    /// <summary>The most of a fee research points may pay: all of a Recovered hunt's, a share of any other.</summary>
    public static int PointsLimit(int tier, int fee, float share)
    {
        return tier <= 1 ? fee : (int) (fee * Math.Clamp(share, 0f, 1f));
    }

    /// <summary>How many times its nodes' research value an artifact pays in points while hunts are on. What it sells for stays.</summary>
    public const int ArtifactPay = 2;

    /// <summary>Reduced prices and fees are rounded to this.</summary>
    public const int PriceStep = 100;

    /// <summary>The share of a list price left this far into the round: all of it at first, then falling evenly to the lowest.</summary>
    public static float RoundShare(float minutes, float start, float end, float lowest)
    {
        return Slide(minutes, start, end, 1f, lowest);
    }

    /// <summary>The share left once a number of other ships and stations have bought the technology.</summary>
    public static float BuyersShare(int buyers, float cut, float lowest)
    {
        return MathF.Max(lowest, 1f - Math.Max(buyers, 0) * cut);
    }

    /// <summary>The share a faction's crew pays: the lowest up to a small crew, then rising evenly to all of it at a full one.</summary>
    public static float CrewShare(int crew, int small, int full, float lowest)
    {
        return Slide(crew, small, full, lowest, 1f);
    }

    /// <summary>What a technology costs. Of the round's cut and the other buyers' only the larger counts; the crew's comes on top.</summary>
    public static int Price(int list, float round, float buyers, float crew, float lowest)
    {
        return Reduced(list, MathF.Max(lowest, MathF.Min(round, buyers) * crew));
    }

    /// <summary>A share of a price or fee, to the nearest <see cref="PriceStep"/> and never above the whole.</summary>
    public static int Reduced(int whole, float share)
    {
        if (share >= 1f || whole <= 0)
            return whole;

        return Math.Clamp((int) MathF.Round(whole * share / PriceStep, MidpointRounding.AwayFromZero) * PriceStep, 0, whole);
    }

    private static float Slide(float at, float from, float to, float first, float last)
    {
        if (at <= from)
            return first;

        return at >= to ? last : first + (last - first) * (at - from) / (to - from);
    }

    /// <summary>What a shard sells for.</summary>
    public static int ShardPrice(int fee)
    {
        return (int) (fee / (float) MaxPatterns * ShardShare);
    }

    /// <summary>What a Construct sells for.</summary>
    public static int ConstructPrice(int fee)
    {
        return (int) (fee / (float) MaxPatterns * ConstructShare);
    }

    /// <summary>The square of a site a tile is in, counted from the bottom left; -1 for none.</summary>
    public static int SquareOf(Box2i bounds, Vector2i tile)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0
            || tile.X < bounds.Left || tile.X >= bounds.Right || tile.Y < bounds.Bottom || tile.Y >= bounds.Top)
            return -1;

        return (tile.Y - bounds.Bottom) * SearchSide / bounds.Height * SearchSide + (tile.X - bounds.Left) * SearchSide / bounds.Width;
    }
}
