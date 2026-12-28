namespace Content.Shared._WG.Blueprints;

/// <summary>The sums behind a hunt, used by the server and shown by the console's window.</summary>
public static class WGBlueprintRules
{
    /// <summary>The most patterns in one request; the fee is the same for one as for all of them.</summary>
    public const int MaxPatterns = 4;

    /// <summary>From this fee up, Locate asks for a second press.</summary>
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
