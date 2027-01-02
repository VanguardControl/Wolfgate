using Robust.Shared.Configuration;

namespace Content.Shared._WG.Noise;

/// <summary>Settings for the noise ledger.</summary>
[CVarDefs]
public sealed class WGNoiseCVars
{
    /// <summary>Seconds for a noise to fade to about a third of what it was.</summary>
    public static readonly CVarDef<float> Linger =
        CVarDef.Create("wg.noise.linger", 4f, CVar.SERVERONLY);

    /// <summary>The loudest one place gets, however much is going on there.</summary>
    public static readonly CVarDef<float> Cap =
        CVarDef.Create("wg.noise.cap", 1.5f, CVar.SERVERONLY);

    /// <summary>How loud one gunshot is. A steady exchange of fire builds to about 1.</summary>
    public static readonly CVarDef<float> Gunshot =
        CVarDef.Create("wg.noise.gunshot", 0.35f, CVar.SERVERONLY);

    /// <summary>How loud a firing thruster is to someone beside it.</summary>
    public static readonly CVarDef<float> Thruster =
        CVarDef.Create("wg.noise.thruster", 0.6f, CVar.SERVERONLY);

    /// <summary>How loud a running generator is to someone beside it.</summary>
    public static readonly CVarDef<float> Generator =
        CVarDef.Create("wg.noise.generator", 0.4f, CVar.SERVERONLY);
}
