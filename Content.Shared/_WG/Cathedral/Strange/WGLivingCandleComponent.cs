using System.Numerics;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Strange;

/// <summary>A candle that burns for one person who has set foot on the Shard, and leans toward them wherever they are.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGLivingCandleComponent : Component
{
    /// <summary>The way its flame lies: one of <see cref="WGCandleField.Ways"/>, straight up, or not at all.</summary>
    [DataField, AutoNetworkedField]
    public byte Way = WGCandleField.Unlit;

    /// <summary>It burns for a member of the Choir.</summary>
    [DataField, AutoNetworkedField]
    public bool Violet;

    /// <summary>How tall it is: one of three.</summary>
    [DataField, AutoNetworkedField]
    public byte Tall;
}

/// <summary>Somebody has pinched out a candle.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCandleSnuffDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Somebody has taken a candle up out of the ash.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCandleTakeDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public enum WGLivingCandleLayers : byte
{
    Wax,
    Flame,
}

/// <summary>Where the candles stand round their tree, and which way a flame lies. Pure functions.</summary>
public static class WGCandleField
{
    /// <summary>The ways a flame can lie, and what stands for one that is upright and for none.</summary>
    public const byte Ways = 16, Upright = 16, Unlit = 255;

    /// <summary>The candles to each ring, from the tree outward, and how many there are places for.</summary>
    private static readonly int[] Rings = { 15, 23, 31, 39, 47 };
    public const int Places = 155;

    private const float First = 3f, Between = 1.6f;

    /// <summary>Where a candle stands, from the tree. The first to come are the nearest to it.</summary>
    public static Vector2 At(int place)
    {
        var ring = 0;
        while (ring < Rings.Length - 1 && place >= Rings[ring])
            place -= Rings[ring++];

        // Set down by hand, one at a time.
        var number = ring * 53 + place;
        var turn = MathF.Tau * (place + 0.16f * MathF.Sin(number * 7.7f)) / Rings[ring] + ring * 1.9f;
        return new Vector2(MathF.Cos(turn), MathF.Sin(turn)) * (First + ring * Between + 0.12f * MathF.Sin(number * 3.1f));
    }

    /// <summary>The way a flame lies that leans along a direction, or upright if it is nearly none.</summary>
    public static byte Way(Vector2 toward)
    {
        return toward.LengthSquared() < 0.25f ? Upright : Way(MathF.Atan2(toward.Y, toward.X));
    }

    /// <summary>The way that is nearest to an angle, in radians from east, going round by the north.</summary>
    public static byte Way(float angle)
    {
        return (byte) (((int) MathF.Round(angle / MathF.Tau * Ways) % Ways + Ways) % Ways);
    }

    /// <summary>One step from the way a flame lies toward another, the shorter way round.</summary>
    public static byte Step(byte from, byte to)
    {
        if (from >= Ways || to >= Ways || from == to)
            return to;

        var round = (to - from + Ways) % Ways;
        return (byte) ((from + (round <= Ways / 2 ? 1 : Ways - 1)) % Ways);
    }
}
