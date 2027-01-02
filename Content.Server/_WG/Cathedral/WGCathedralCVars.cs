using Robust.Shared.Configuration;

namespace Content.Server._WG.Cathedral;

/// <summary>The setting that keeps the Monolithian Shard out of a server's rounds.</summary>
[CVarDefs]
public sealed class WGCathedralCVars
{
    /// <summary>Whether the Shard gets its gate in the Coda and rises by itself. Off, an admin can still do both by hand.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.cathedral.enabled", true, CVar.SERVERONLY);
}
