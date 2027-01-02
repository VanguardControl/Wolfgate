using Content.Shared._WG.Cathedral.Laws;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Land;

/// <summary>What the shelves in the crypts say, and when: each has a line and a moment of its own by where it stands. Pure, for both sides.</summary>
public static class WGCryptVoices
{
    /// <summary>How many lines there are, and how many are read at once: the nearest.</summary>
    public const int Lines = 40, Most = 3;

    /// <summary>Seconds from the beginning of a shelf's line until it says it again, and that it takes to say.</summary>
    public const double Round = 18, Speaks = 3;

    /// <summary>Tiles from which a shelf is made out, and round a gap within which they are quiet.</summary>
    public const float Reach = 5f, Gap = 4f;

    /// <summary>Which line a shelf has, from 1. Dealt by place, so that none is near its like.</summary>
    public static int Line(Vector2i tile)
    {
        return ((7 * tile.X + 11 * tile.Y) % Lines + Lines) % Lines + 1;
    }

    /// <summary>When in its round a shelf begins. These two numbers spread the starts evenly along a wall and across a passage.</summary>
    public static double Start(Vector2i tile)
    {
        var at = 0.618034 * tile.X + 0.445042 * tile.Y;
        return Round * (at - Math.Floor(at));
    }

    /// <summary>Seconds a shelf has been saying its line, or null while it is quiet. Everything stops when the stroke is rung.</summary>
    public static double? Into(Vector2i tile, double t, bool rung = true)
    {
        if (rung && WGCathedralBreath.Held(t))
            return null;

        var start = Start(tile);
        // Whatever was cut off by the bell goes on after it from where it was.
        var cut = Since(WGCathedralBreath.Stroke, start) + t;
        if (rung && t < Speaks && cut < Speaks)
            return cut;

        var into = Since(t, start);
        return into < Speaks ? into : null;
    }

    private static double Since(double t, double start)
    {
        var into = (t - start) % Round;
        return into < 0 ? into + Round : into;
    }
}

/// <summary>On the level of the crypts: where a box was taken and nothing has been put in its place. The shelves round there are quiet.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGCryptGapsComponent : Component
{
    /// <summary>The tiles, in the level's own frame.</summary>
    [DataField, AutoNetworkedField]
    public List<Vector2i> Gaps = new();

    /// <summary>Whether the shelves round a tile are quiet.</summary>
    public bool Quiet(Vector2i tile)
    {
        foreach (var gap in Gaps)
        {
            if ((gap - tile).LengthSquared <= WGCryptVoices.Gap * WGCryptVoices.Gap)
                return true;
        }

        return false;
    }
}

[Serializable, NetSerializable]
public enum WGRecorderVisuals : byte
{
    Light,
}

/// <summary>The little light on a recorder: amber, or white while whoever is on it is near.</summary>
[Serializable, NetSerializable]
public enum WGRecorderLight : byte
{
    Amber,
    White,
}
