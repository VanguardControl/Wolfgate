using Robust.Shared.Configuration;

namespace Content.Shared._WG.Psionics.Undertow;

/// <summary>The Undertow's numbers: Look, Sink and the Deep.</summary>
[CVarDefs]
public sealed class WGPsionicUndertowCVars
{
    /// <summary>Tiles a sunk psion may walk for each Hold.</summary>
    public static readonly CVarDef<float> MoveTiles =
        CVarDef.Create("wg.psionics.undertow.move_tiles", 12f, CVar.SERVERONLY);

    /// <summary>Seconds between choosing to rise and breaking the surface.</summary>
    public static readonly CVarDef<float> RiseSeconds =
        CVarDef.Create("wg.psionics.undertow.rise_seconds", 0.5f, CVar.SERVERONLY);

    /// <summary>Gunfire this close pulls the sunk up.</summary>
    public static readonly CVarDef<float> GunRange =
        CVarDef.Create("wg.psionics.undertow.gun_range", 6f, CVar.SERVERONLY);

    /// <summary>A blast this close throws the sunk out, stunned.</summary>
    public static readonly CVarDef<float> BlastRange =
        CVarDef.Create("wg.psionics.undertow.blast_range", 12f, CVar.SERVERONLY);

    public static readonly CVarDef<float> BlastStun =
        CVarDef.Create("wg.psionics.undertow.blast_stun", 2f, CVar.SERVERONLY);

    /// <summary>How far a looking psion sees other psions.</summary>
    public static readonly CVarDef<float> SightRange =
        CVarDef.Create("wg.psionics.undertow.sight_range", 15f, CVar.SERVERONLY);

    /// <summary>How far a looking psion sees noise as weather.</summary>
    public static readonly CVarDef<float> WeatherRange =
        CVarDef.Create("wg.psionics.undertow.weather_range", 25f, CVar.SERVERONLY);

    /// <summary>Seconds the water stays disturbed where something loud or a death happened.</summary>
    public static readonly CVarDef<float> EchoSeconds =
        CVarDef.Create("wg.psionics.undertow.echo_seconds", 120f, CVar.SERVERONLY);

    /// <summary>Seconds someone brought back from the Deep lies knocked down.</summary>
    public static readonly CVarDef<float> DeepKnockdown =
        CVarDef.Create("wg.psionics.undertow.deep_knockdown", 2f, CVar.SERVERONLY);
}
