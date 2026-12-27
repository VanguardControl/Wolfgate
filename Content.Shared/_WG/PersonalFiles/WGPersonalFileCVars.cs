using Robust.Shared.Configuration;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>Server settings of personal files.</summary>
[CVarDefs]
public sealed class WGPersonalFileCVars
{
    /// <summary>Whether there are personal files at all. Off, what is saved is kept, and nobody can read or write it.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.files.enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Whether characters can write in each other's files during a round.</summary>
    public static readonly CVarDef<bool> Entries =
        CVarDef.Create("wg.files.entries", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Whether the emergency card can be read.</summary>
    public static readonly CVarDef<bool> Card =
        CVarDef.Create("wg.files.card", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Whether files can be printed, scanned and altered.</summary>
    public static readonly CVarDef<bool> Paper =
        CVarDef.Create("wg.files.paper", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Whether the broker deals in files.</summary>
    public static readonly CVarDef<bool> Broker =
        CVarDef.Create("wg.files.broker", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Whether staff can read and take out what is in the Private part. Off, they only learn that there is something. The creator says which it is.</summary>
    public static readonly CVarDef<bool> StaffPrivate =
        CVarDef.Create("wg.files.staff_private", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>The most letters in the free text of one part of a file.</summary>
    public static readonly CVarDef<int> MaxLength =
        CVarDef.Create("wg.files.max_length", 4000, CVar.SERVER | CVar.REPLICATED);
}
