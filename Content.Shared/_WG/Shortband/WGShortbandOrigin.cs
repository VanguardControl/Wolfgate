using System.Text;
using Robust.Shared.Configuration;

namespace Content.Shared._WG.Shortband;

/// <summary>Client preferences for shortband transmissions.</summary>
[CVarDefs]
public sealed class WGShortbandCVars
{
    /// <summary>Whether to show the recorded grid name in chat instead of the signal marker.</summary>
    public static readonly CVarDef<bool> ShowOrigin =
        CVarDef.Create("wg.chat.show_shortband_origin", false, CVar.CLIENTONLY | CVar.ARCHIVE);
}

/// <summary>Encodes a transmission-time grid name safely in a chat markup tag.</summary>
public static class WGShortbandOrigin
{
    public const string Tag = "wgshortband";
    private const string Unknown = "-";

    /// <summary>Creates a link whose payload cannot be interpreted as markup.</summary>
    public static string Link(string? origin)
    {
        var payload = string.IsNullOrWhiteSpace(origin) ? Unknown : Convert.ToBase64String(Encoding.UTF8.GetBytes(origin));
        return $"[{Tag}=\"{payload}\"/]";
    }

    /// <summary>Reads a link payload; a null origin means the grid was unknown.</summary>
    public static bool TryRead(string payload, out string? origin)
    {
        origin = null;
        if (payload == Unknown)
            return true;

        var bytes = new byte[payload.Length];
        if (!Convert.TryFromBase64String(payload, bytes, out var length) || length == 0)
            return false;

        origin = Encoding.UTF8.GetString(bytes, 0, length);
        return true;
    }
}
