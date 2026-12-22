using Robust.Shared.Configuration;

namespace Content.Shared._WG.Proteans;

/// <summary>Protean settings.</summary>
[CVarDefs]
public sealed class WGProteanCVars
{
    /// <summary>Minutes before a seed nobody has fed reforms by itself; 0 turns that off, and drawing in slurry meanwhile.</summary>
    public static readonly CVarDef<float> SelfReformMinutes =
        CVarDef.Create("wg.protean.self_reform_minutes", 15f, CVar.SERVERONLY);

    /// <summary>Whether Protean bodies are drawn with the shader of their look, or as plain tinted sprites.</summary>
    public static readonly CVarDef<bool> GooShader =
        CVarDef.Create("wg.protean.goo_shader", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}
