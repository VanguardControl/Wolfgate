using Robust.Shared.Configuration;

namespace Content.Shared._WG.CCVar;

/// <summary>Settings for berths at a public drydock that ships wait in line for.</summary>
[CVarDefs]
public sealed class DrydockCVars
{
    /// <summary>Seconds without work after which a ship is asked to give its berth to one that waits, such as 180. 0 never asks.</summary>
    public static readonly CVarDef<float> IdleSeconds =
        CVarDef.Create("wg.drydock.idle_seconds", 0f, CVar.SERVERONLY);

    /// <summary>The same for a ship whose owner or crew are on the drydock, so they can get back aboard.</summary>
    public static readonly CVarDef<float> IdleAshoreSeconds =
        CVarDef.Create("wg.drydock.idle_ashore_seconds", 300f, CVar.SERVERONLY);

    /// <summary>The most seconds a ship may sit in a berth that is booked for another one before it is asked.</summary>
    public static readonly CVarDef<float> IdleBookedSeconds =
        CVarDef.Create("wg.drydock.idle_booked_seconds", 30f, CVar.SERVERONLY);

    /// <summary>Seconds between that warning and the ship being moved out of its berth.</summary>
    public static readonly CVarDef<float> IdleWarningSeconds =
        CVarDef.Create("wg.drydock.idle_warning_seconds", 60f, CVar.SERVERONLY);

    /// <summary>The most seconds a ship's countdown can stand still in all while something keeps it from being moved.</summary>
    public static readonly CVarDef<float> IdlePauseSeconds =
        CVarDef.Create("wg.drydock.idle_pause_seconds", 60f, CVar.SERVERONLY);

    /// <summary>Seconds in all, between two jobs, that booking the berth a ship is already in keeps it from being asked.</summary>
    public static readonly CVarDef<float> BookingShieldSeconds =
        CVarDef.Create("wg.drydock.booking_shield_seconds", 60f, CVar.SERVERONLY);

    /// <summary>Seconds after a ship was last shot at that it isn't moved.</summary>
    public static readonly CVarDef<float> ShotSeconds =
        CVarDef.Create("wg.drydock.shot_seconds", 120f, CVar.SERVERONLY);

    /// <summary>Seconds a ship keeps its place in line for a berth.</summary>
    public static readonly CVarDef<float> LineSeconds =
        CVarDef.Create("wg.drydock.line_seconds", 900f, CVar.SERVERONLY);

    /// <summary>How far from the drydock, in metres, a ship can wait in line.</summary>
    public static readonly CVarDef<float> LineRange =
        CVarDef.Create("wg.drydock.line_range", 2000f, CVar.SERVERONLY);

    /// <summary>Seconds a player who left the game keeps their place in line.</summary>
    public static readonly CVarDef<float> LineAwaySeconds =
        CVarDef.Create("wg.drydock.line_away_seconds", 120f, CVar.SERVERONLY);

    /// <summary>Seconds a player can't wait in line after a berth booked for them went unused.</summary>
    public static readonly CVarDef<float> LineBarSeconds =
        CVarDef.Create("wg.drydock.line_bar_seconds", 600f, CVar.SERVERONLY);
}
