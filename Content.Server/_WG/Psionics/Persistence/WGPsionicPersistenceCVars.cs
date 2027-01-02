using Robust.Shared.Configuration;

namespace Content.Server._WG.Psionics.Persistence;

/// <summary>Whether psions are kept between rounds.</summary>
[CVarDefs]
public sealed class WGPsionicPersistenceCVars
{
    /// <summary>Loads each spawned character's saved psionics and writes it back as it changes. Off, neither happens.</summary>
    public static readonly CVarDef<bool> Persistence =
        CVarDef.Create("wg.psionics.persistence", true, CVar.SERVERONLY);
}
