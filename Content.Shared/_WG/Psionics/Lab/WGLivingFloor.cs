using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Lab;

/// <summary>
/// The pool of light an Esper makes in the lab's sensor floor (<see cref="WGLivingTilePrototype"/>). It is the same size
/// for everybody, so it gives away who is an Esper but never how strong they are, their Holds or what they owe.
/// </summary>
public static class WGLivingFloor
{
    /// <summary>The lab's own sensor floor.</summary>
    public const string Tile = "WGEsperLabSensitive";

    /// <summary>Tiles from the feet to where the last cell goes dark, in silence.</summary>
    public const float Reach = 2.8f;

    /// <summary>Seconds a cell takes to go dark behind somebody.</summary>
    public const float Afterglow = 3.5f;

    /// <summary>What is left of the pool under an Esper the field can hardly pass through: little more than the cell underfoot.</summary>
    public const float Faint = 0.3f;

    /// <summary>How far off the sensor floor, in tiles, somebody still wakes it.</summary>
    public const int Near = 2;

    /// <summary>
    /// How brightly a cell answers from this far away, 0 to 1. Noise wears the pool away from its edge and leaves the
    /// cell underfoot for last.
    /// </summary>
    public static float Level(float distance, float strength, bool still = false)
    {
        if (strength <= 0f)
            return 0f;

        var reach = Reach * Math.Min(strength, 1f) * (still ? 1.25f : 1f);
        var level = Math.Clamp(1f - distance / Math.Max(reach, 0.75f), 0f, 1f);
        return level * (0.6f + 0.4f * Math.Min(strength, 1f));
    }

    /// <summary>How much of the pool is left at each step of noise, from silent to loud.</summary>
    public static float Quiet(int band)
    {
        return band switch
        {
            <= 0 => 1f,
            1 => 0.85f,
            2 => 0.6f,
            _ => 0.4f,
        };
    }

    /// <summary>A signature too dark to show as light is lifted until it does, keeping its hue.</summary>
    public static Color Readable(Color colour)
    {
        const float least = 0.35f;
        var bright = 0.2126f * colour.R + 0.7152f * colour.G + 0.0722f * colour.B;
        if (bright >= least)
            return colour.WithAlpha(1f);

        var lift = (least - bright) / (1f - bright);
        return new Color(colour.R + (1f - colour.R) * lift, colour.G + (1f - colour.G) * lift, colour.B + (1f - colour.B) * lift);
    }
}

/// <summary>
/// The sensor floor feels this body. An Esper only has it while they stand on or beside the floor, so it tells nobody
/// anything the floor isn't already showing.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGFloorPresenceComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Colour = WGPsionics.FieldBlue;

    /// <summary>How much of the pool the noise and the interference have left, 0 to 1.</summary>
    [DataField, AutoNetworkedField]
    public float Strength = 1f;

    /// <summary>Being Still: the pool spreads a little and breathes.</summary>
    [DataField, AutoNetworkedField]
    public bool Still;
}

/// <summary>A sensor cell that somebody burnt out. It stays dark until its glass is mended.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGFloorCellComponent : Component
{
    /// <summary>The break has been filled with gold, and the cell answers again.</summary>
    [DataField, AutoNetworkedField]
    public bool Mended;
}

[Serializable, NetSerializable]
public enum WGFloorCellLayers : byte
{
    Seam,
}

/// <summary>One letter of Silence code and the cell it is written in.</summary>
[Serializable, NetSerializable]
public readonly record struct WGFloorLetter(Vector2i At, char Letter);

/// <summary>The floor writes something, one cell after another.</summary>
[Serializable, NetSerializable]
public sealed class WGFloorWritingEvent(NetEntity grid, List<WGFloorLetter> letters, Color colour, float seconds) : EntityEventArgs
{
    public readonly NetEntity Grid = grid;
    public readonly List<WGFloorLetter> Letters = letters;
    public readonly Color Colour = colour;

    /// <summary>How long the finished word stands.</summary>
    public readonly float Seconds = seconds;
}
