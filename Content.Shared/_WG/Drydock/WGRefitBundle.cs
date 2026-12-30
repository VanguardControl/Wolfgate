using System.Globalization;
using System.Text;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Drydock;

/// <summary>
/// A drydock order for several refit lines in one job, written as a refit id so it travels the console, terminal and
/// booking paths that refits take: the price it was quoted at, then each line or side order with its tier, then the bill of
/// materials and parts it was quoted at where those pay for it.
/// </summary>
public static class WGRefitBundle
{
    private const string Prefix = "wg-all:";
    private const char BillMark = '|';

    /// <summary>Most lines one order may name, and most entries its bill may have, which bounds what a client can send.</summary>
    public const int MaxLines = 32, MaxBill = 128;

    /// <summary>The refit id that fits every pick, for no more than the quoted price or bill.</summary>
    public static string Key(List<(string Refit, int Tier)> picks, int quoted = 0, Dictionary<string, int>? bill = null)
    {
        var key = new StringBuilder(Prefix);
        key.Append(quoted.ToString(CultureInfo.InvariantCulture)).Append(":");
        for (var i = 0; i < picks.Count; i++)
        {
            if (i > 0)
                key.Append(";");

            key.Append(picks[i].Refit).Append("#").Append(picks[i].Tier.ToString(CultureInfo.InvariantCulture));
        }

        if (bill == null || bill.Count == 0)
            return key.ToString();

        var mark = "|";
        foreach (var (id, amount) in bill)
        {
            key.Append(mark).Append(id).Append("=").Append(amount.ToString(CultureInfo.InvariantCulture));
            mark = ",";
        }

        return key.ToString();
    }

    /// <summary>Materials and parts as one bill, by prototype.</summary>
    public static Dictionary<string, int> Bill(Dictionary<string, int> materials, Dictionary<string, int> parts)
    {
        var bill = new Dictionary<string, int>(materials);
        foreach (var (id, amount) in parts)
        {
            bill[id] = bill.GetValueOrDefault(id) + amount;
        }

        return bill;
    }

    /// <summary>Whether a bill asks for more of anything than the quoted one.</summary>
    public static bool Exceeds(Dictionary<string, int> bill, Dictionary<string, int> quoted)
    {
        foreach (var (id, amount) in bill)
        {
            if (amount > quoted.GetValueOrDefault(id))
                return true;
        }

        return false;
    }

    /// <summary>The bill an order was confirmed at; empty when it names none, or a broken one.</summary>
    public static Dictionary<string, int> ReadBill(string? key)
    {
        var bill = new Dictionary<string, int>();
        if (key == null || !IsBundle(key))
            return bill;

        var start = key.IndexOf(BillMark);
        if (start < 0)
            return bill;

        foreach (var entry in key.Substring(start + 1).Split(','))
        {
            var mark = entry.LastIndexOf('=');
            if (mark <= 0 || bill.Count >= MaxBill
                || !int.TryParse(entry.Substring(mark + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
                return new Dictionary<string, int>();

            bill[entry.Substring(0, mark)] = amount;
        }

        return bill;
    }

    /// <summary>Whether a refit id is an order for several lines.</summary>
    public static bool IsBundle(string? key)
    {
        return key != null && key.StartsWith(Prefix, StringComparison.Ordinal);
    }

    /// <summary>Reads an order for several lines out of a refit id; false for any other refit, or a broken one.</summary>
    public static bool TryParse(string? key, out int quoted, out List<(string Refit, int Tier)> picks)
    {
        quoted = 0;
        picks = new List<(string Refit, int Tier)>();
        if (key == null || !IsBundle(key))
            return false;

        var end = key.IndexOf(BillMark);
        var body = end < 0 ? key.Substring(Prefix.Length) : key.Substring(Prefix.Length, end - Prefix.Length);
        var colon = body.IndexOf(':');
        if (colon <= 0 || !int.TryParse(body.Substring(0, colon), NumberStyles.None, CultureInfo.InvariantCulture, out quoted))
            return false;

        foreach (var entry in body.Substring(colon + 1).Split(';'))
        {
            var mark = entry.LastIndexOf('#');
            if (mark <= 0 || picks.Count >= MaxLines
                || !int.TryParse(entry.Substring(mark + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var tier))
                return false;

            picks.Add((entry.Substring(0, mark), tier));
        }

        return picks.Count > 0;
    }
}

/// <summary>Asks what an order for several refit lines would cost and how long it would take.</summary>
[Serializable, NetSerializable]
public sealed class WGDrydockFitAllQuoteRequestMessage(string order) : WGDrydockBerthMessage
{
    /// <summary>The order, as <see cref="WGRefitBundle.Key"/> writes it.</summary>
    public string Order = order;
}

/// <summary>Sent to the one viewer who asked for a price on several refit lines.</summary>
[Serializable, NetSerializable]
public sealed class WGDrydockFitAllQuoteMessage(WGDrydockFitAllQuote quote, NetEntity? berth) : BoundUserInterfaceMessage
{
    /// <summary>The quote.</summary>
    public readonly WGDrydockFitAllQuote Quote = quote;

    /// <summary>The berth console a terminal asked for, or null at the console.</summary>
    public readonly NetEntity? Berth = berth;
}

/// <summary>What fitting several refit lines in one job comes to for one viewer.</summary>
[Serializable, NetSerializable]
public sealed class WGDrydockFitAllQuote
{
    /// <summary>The order quoted, so a late answer to an older one can be told apart.</summary>
    public string Order = string.Empty;

    /// <summary>Localized reason nothing can be fitted, or null.</summary>
    public string? Denial;

    /// <summary>The viewer's price for all of it; 0 on a console that charges materials.</summary>
    public int Price;

    /// <summary>Most seconds it should take with the power the cranes have now.</summary>
    public int Seconds;

    /// <summary>Usual price of each line that has something to fit, by refit id. A line that isn't here has nothing.</summary>
    public Dictionary<string, int> Lines = new();

    /// <summary>Bill when paying with materials.</summary>
    public Dictionary<string, int> Materials = new();

    /// <summary>Parts taken from the parts silos in place of materials, by prototype.</summary>
    public Dictionary<string, int> Parts = new();
}
