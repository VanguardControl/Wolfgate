using System.Globalization;
using System.Linq;
using System.Text;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Academy;

/// <summary>How far Academy Arxum says an Esper can be trusted. It says nothing about how strong they are.</summary>
[Serializable, NetSerializable]
public enum WGEsperCertificate : byte
{
    None,
    Spark,
    Luminary,
    Radiant,

    /// <summary>Given with the Astral pin and never signed for.</summary>
    Astral,
}

/// <summary>Something the lab has to see before a certificate can be signed.</summary>
[Serializable, NetSerializable]
public enum WGEsperProof : byte
{
    /// <summary>A full reading in the scanner chair. It is what opens a file.</summary>
    Reading,

    /// <summary>Stillness, held for forty seconds or more.</summary>
    Stillness,

    /// <summary>The blind plate, right at least four times out of five.</summary>
    BlindPlate,

    /// <summary>A controlled cast, right every time.</summary>
    ControlledCast,

    /// <summary>Another Esper brought through a trial.</summary>
    Taught,

    /// <summary>The Astral pin, bound to them. The lab has nothing to do with it.</summary>
    Pin,
}

/// <summary>What each certificate asks for.</summary>
public static class WGEsperCertificates
{
    private static readonly WGEsperProof[] Spark = { WGEsperProof.Reading, WGEsperProof.Stillness };
    private static readonly WGEsperProof[] Luminary = { WGEsperProof.BlindPlate, WGEsperProof.ControlledCast };
    private static readonly WGEsperProof[] Radiant = { WGEsperProof.Taught };
    private static readonly WGEsperProof[] Astral = { WGEsperProof.Pin };

    /// <summary>What a certificate asks for on top of the ones below it.</summary>
    public static IReadOnlyList<WGEsperProof> Needs(WGEsperCertificate certificate)
    {
        return certificate switch
        {
            WGEsperCertificate.Spark => Spark,
            WGEsperCertificate.Luminary => Luminary,
            WGEsperCertificate.Radiant => Radiant,
            WGEsperCertificate.Astral => Astral,
            _ => Array.Empty<WGEsperProof>(),
        };
    }

    /// <summary>The highest certificate somebody could be signed for, with everything asked by the ones below it.</summary>
    public static WGEsperCertificate Earned(ICollection<WGEsperProof> seen)
    {
        var earned = WGEsperCertificate.None;
        for (var next = WGEsperCertificate.Spark; next <= WGEsperCertificate.Radiant; next++)
        {
            if (!Needs(next).All(seen.Contains))
                break;

            earned = next;
        }

        return earned;
    }

    /// <summary>What a Handler wrote as it goes on a card: no more than there is room for, and nothing a pen can't write.</summary>
    public static string Written(string text)
    {
        var written = new StringBuilder();
        var lines = 1;
        foreach (var rune in text.Trim().EnumerateRunes())
        {
            if (written.Length + rune.Utf16SequenceLength > WGEsperCertificateEntryMessage.MaxText)
                break;

            if (rune.Value == '\n')
                written.Append(lines++ < WGEsperCertificateEntryMessage.MaxLines ? '\n' : ' ');
            else if (!Rune.IsControl(rune))
                written.Append(rune.ToString());
        }

        return written.ToString().TrimEnd();
    }

    /// <summary>The number on the front of a file.</summary>
    public static string Number(int number)
    {
        return Loc.GetString("wg-esper-number", ("number", $"{number:0000}"));
    }

    /// <summary>A day as the Academy writes it. Its calendar is five hundred years ahead of ours, like the ASF's.</summary>
    public static string Day(DateTime day)
    {
        return $"{day.ToString("dd MMM", CultureInfo.InvariantCulture).ToUpperInvariant()} {day.Year + 500}";
    }

    /// <summary>The same without its year, for a line on a card that has one already.</summary>
    public static string Short(string day)
    {
        return day.Length > 6 ? day[..6] : day;
    }

    /// <summary>The name of a certificate's string, which is also the start of the names of the others about it.</summary>
    public static string Key(WGEsperCertificate certificate)
    {
        return $"wg-esper-certificate-{certificate.ToString().ToLowerInvariant()}";
    }

    public static string Key(WGEsperProof proof)
    {
        return $"wg-esper-proof-{proof.ToString().ToLowerInvariant()}";
    }
}
