using System.Globalization;
using System.Linq;
using Content.Server.Database;
using Content.Shared._WG.Psionics.Academy;

namespace Content.Server._WG.Psionics.Academy;

/// <summary>A certificate taken back: when, by which Handler, and which Envoy agreed to it.</summary>
public sealed record WGEsperWithdrawal(DateTime At, string By, string With);

/// <summary>A Handler waiting for the Envoy to agree: their saved character, their name, and why they asked.</summary>
public sealed record WGEsperRequest(int Id, string By, string Why);

/// <summary>One Esper's file on the register.</summary>
public sealed class WGEsperFile(int id)
{
    private const string DayFormat = "yyyy-MM-dd";

    /// <summary>Their saved character.</summary>
    public readonly int Id = id;

    /// <summary>0 for somebody the lab has never read and only a judge has written up.</summary>
    public int Number;

    public string Name = string.Empty;
    public string Species = string.Empty;
    public readonly Dictionary<WGEsperProof, DateTime> Seen = new();

    /// <summary>What a Handler last signed for, whether or not it still stands.</summary>
    public WGEsperCertificate Signed;
    public string Signer = string.Empty;
    public DateTime SignedAt;
    public WGEsperWithdrawal? Withdrawn;
    public WGEsperRequest? Asked;

    /// <summary>What a Handler wrote in their certificate by hand, and which one. A new certificate keeps it until somebody writes over it.</summary>
    public string Entry = string.Empty;
    public string EntryBy = string.Empty;

    /// <summary>A judge has charged them with practising without a certificate.</summary>
    public bool WrittenUp;

    /// <summary>They wear the Astral pin, which stands above anything a Handler signs.</summary>
    public bool Astral => Seen.ContainsKey(WGEsperProof.Pin);

    /// <summary>The certificate they hold today.</summary>
    public WGEsperCertificate Certificate => Astral ? WGEsperCertificate.Astral : Withdrawn == null ? Signed : WGEsperCertificate.None;

    /// <summary>Nothing is left on it that anybody would keep a file for.</summary>
    public bool Empty => Number == 0 && !WrittenUp && !Astral;

    public static WGEsperFile From(WolfgateEsperFile row)
    {
        var file = new WGEsperFile(row.ProfileId)
        {
            Number = row.Number,
            Name = row.Name,
            Species = row.Species,
            Signed = Enum.IsDefined((WGEsperCertificate) row.Certificate) ? (WGEsperCertificate) row.Certificate : WGEsperCertificate.None,
            Signer = row.Signer ?? string.Empty,
            SignedAt = row.SignedAt ?? default,
            Withdrawn = row.WithdrawnAt is { } at ? new WGEsperWithdrawal(at, row.WithdrawnBy ?? string.Empty, row.WithdrawnWith ?? string.Empty) : null,
            Asked = row.AskedById is { } asker ? new WGEsperRequest(asker, row.AskedBy ?? string.Empty, row.AskedWhy ?? string.Empty) : null,
            WrittenUp = row.WrittenUp,
            Entry = row.Entry ?? string.Empty,
            EntryBy = row.EntryBy ?? string.Empty,
        };

        foreach (var entry in row.Seen.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = entry.Split('=');
            if (pair.Length == 2 && Enum.TryParse<WGEsperProof>(pair[0], out var proof)
                && DateTime.TryParseExact(pair[1], DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var day))
                file.Seen[proof] = day;
        }

        return file;
    }

    public WolfgateEsperFile Row()
    {
        return new WolfgateEsperFile
        {
            ProfileId = Id,
            Number = Number,
            Name = Name,
            Species = Species,
            Seen = string.Join(',', Seen.OrderBy(s => s.Key).Select(s => $"{s.Key}={s.Value.ToString(DayFormat, CultureInfo.InvariantCulture)}")),
            Certificate = (int) Signed,
            Signer = Signer == string.Empty ? null : Signer,
            SignedAt = Signed == WGEsperCertificate.None ? null : SignedAt,
            WithdrawnAt = Withdrawn?.At,
            WithdrawnBy = Withdrawn?.By,
            WithdrawnWith = Withdrawn?.With,
            AskedById = Asked?.Id,
            AskedBy = Asked?.By,
            AskedWhy = Asked?.Why,
            WrittenUp = WrittenUp,
            Entry = Entry == string.Empty ? null : Entry,
            EntryBy = Entry == string.Empty ? null : EntryBy,
        };
    }

    /// <summary>What the lab has seen, in the order it is asked for.</summary>
    public List<WGEsperSeen> SeenDays()
    {
        return Seen.OrderBy(s => s.Key).Select(s => new WGEsperSeen(s.Key, WGEsperCertificates.Day(s.Value))).ToList();
    }
}
