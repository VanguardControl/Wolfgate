using System.Numerics;
using Content.Shared._WG.Cathedral.Laws;

namespace Content.Shared._WG.Cathedral.Nave;

/// <summary>Which way one of those in the pews looks. They all sit with their faces to the altar.</summary>
public enum WGLook : byte
{
    Ahead,
    Left,
    Right,
}

/// <summary>A visitor in the nave: where, which part is theirs, whether they are too far gone to be missed, when they last came in, and how far and how long they are heard.</summary>
public readonly record struct WGNaveVisitor(Vector2 At, WGSongPart Part, bool Whole, long Hummed, float Loud = 0f, TimeSpan Until = default);

/// <summary>The nave and the choir of the great church, and what goes on in them by the clock. Pure functions, for both sides.</summary>
public static class WGCathedralNave
{
    /// <summary>Seats that count, and those among them that are filled when a round begins.</summary>
    public const int Seats = 120, AtFirst = 30;

    /// <summary>Between two strokes in the nave while one hand does the work of two, and how long each lasts.</summary>
    public const double Third = WGCathedralBreath.Length / 3, Lasts = WGCathedralBreath.Length - WGCathedralBreath.Stroke;

    /// <summary>Seconds into somebody's turn that the heads begin to come round, and over which they do and go back.</summary>
    private const double Waits = 1, Straggle = 0.5, Back = 0.1;

    /// <summary>Seconds over which those who have opened their eyes shut them again.</summary>
    private const double Shuts = 2;

    /// <summary>How long they sing the close for.</summary>
    public static readonly TimeSpan Close = TimeSpan.FromSeconds(24);

    /// <summary>Whether a place, measured from the middle of the church, is in the nave, the choir or the sanctuary.</summary>
    public static bool Contains(Vector2 at)
    {
        return at is { X: >= -9.5f and <= 9.5f, Y: >= -33.5f and < 25.5f }
            || at is { X: >= -7.5f and <= 7.5f, Y: >= 25.5f and < 28.5f }
            || at is { X: >= -5.5f and <= 5.5f, Y: >= 28.5f and < 31.5f };
    }

    /// <summary>Whether it is one of the strokes that only the nave has, three to a breath, the last of them the world's own.</summary>
    public static bool Held(TimeSpan now)
    {
        return WGCathedralBreath.At(now) % Third >= Third - Lasts;
    }

    /// <summary>How far into a breath it would be if each of the nave's own strokes were the world's: from its beginning after one, and to its end before the next.</summary>
    public static double Into(TimeSpan now)
    {
        var at = WGCathedralBreath.At(now) % Third;
        return at < Third / 2 ? at : at + WGCathedralBreath.Length - Third;
    }

    /// <summary>Which way somebody in the pews looks: at whoever has the next part, until they come in with it.</summary>
    public static WGLook Look(Vector2 seat, IReadOnlyList<WGNaveVisitor> visitors, TimeSpan now, float late)
    {
        // Nobody turns out of turn, and between two turns nobody has had time to turn back at once either.
        if (WGCathedralBreath.Turn(now - TimeSpan.FromSeconds(Waits + Straggle * late)) is not { } part
            || WGCathedralBreath.Turn(now - TimeSpan.FromSeconds(Back * late)) != part)
            return WGLook.Ahead;

        var breath = WGCathedralBreath.Count(now);
        var nearest = float.MaxValue;
        var look = WGLook.Ahead;
        foreach (var visitor in visitors)
        {
            if (visitor.Part != part || visitor.Whole || visitor.Hummed == breath)
                continue;

            var off = visitor.At - seat;
            if (off.LengthSquared() >= nearest)
                continue;

            nearest = off.LengthSquared();
            look = Toward(off);
        }

        return look;
    }

    /// <summary>Whether somebody in the pews has heard a visitor and has their eyes open for it, and which way they look then: at the nearest one, whoever has the tune.</summary>
    public static bool Woken(Vector2 seat, IReadOnlyList<WGNaveVisitor> visitors, TimeSpan now, float late, out WGLook look)
    {
        look = WGLook.Ahead;
        var nearest = float.MaxValue;
        foreach (var visitor in visitors)
        {
            var off = visitor.At - seat;
            var distance = off.LengthSquared();
            if (distance > visitor.Loud * visitor.Loud || distance >= nearest || now >= visitor.Until + TimeSpan.FromSeconds(Shuts * late))
                continue;

            nearest = distance;
            look = Toward(off);
        }

        return nearest < float.MaxValue;
    }

    /// <summary>On which side the Precentor lowers a hand: that of the nearest visitor who has made themselves heard. Ahead if nobody has.</summary>
    public static WGLook Lowers(Vector2 at, IReadOnlyList<WGNaveVisitor> visitors, TimeSpan now)
    {
        var nearest = float.MaxValue;
        var side = WGLook.Ahead;
        foreach (var visitor in visitors)
        {
            var off = visitor.At - at;
            if (now >= visitor.Until || off.LengthSquared() >= nearest)
                continue;

            nearest = off.LengthSquared();
            side = off.X < 0f ? WGLook.Left : WGLook.Right;
        }

        return side;
    }

    /// <summary>Which hand the Precentor has for whoever stands on one side: that one, or the other once that one is seen to. Ahead if there is none.</summary>
    public static WGLook Offers(WGLook side, bool leftDone, bool rightDone)
    {
        return side switch
        {
            WGLook.Left when leftDone => rightDone ? WGLook.Ahead : WGLook.Right,
            WGLook.Right when rightDone => leftDone ? WGLook.Ahead : WGLook.Left,
            _ => side,
        };
    }

    /// <summary>Which way to turn for something. Straight in front of them there is nothing to turn for.</summary>
    private static WGLook Toward(Vector2 off)
    {
        return off.Y > 0f && MathF.Abs(off.X) < 0.75f ? WGLook.Ahead : off.X < 0f ? WGLook.Left : WGLook.Right;
    }
}
