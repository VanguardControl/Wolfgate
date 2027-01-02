using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Keystones;

/// <summary>A Keystone's storm or wave while it plays out, in the colour of the Esper who called it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGPsionicCelestialComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Colour = Color.White;
}

/// <summary>The sprite layer that takes the Esper's colour.</summary>
[Serializable, NetSerializable]
public enum WGPsionicCelestialLayers : byte
{
    Tint,
}

/// <summary>
/// The King Tide's shape, shared with the script that draws it (Tools/_WG/Psionics/Celestial): how far the front has
/// come, how wide it is there and how far its edges hang back.
/// </summary>
public static class WGPsionicTideShape
{
    public const float Length = 7f;
    public const float NearWidth = 0.5f;
    public const float FarWidth = 5f;

    /// <summary>Tiles the middle of the front has travelled at <paramref name="life"/>, from 0 to 1.</summary>
    public static float Front(float life)
    {
        return Length * (1f - MathF.Pow(1f - Math.Clamp(life, 0f, 1f), 1.5f));
    }

    /// <summary>Half the wave's width, this many tiles out.</summary>
    public static float Half(float distance)
    {
        return (NearWidth + (FarWidth - NearWidth) * Math.Clamp(distance / Length, 0f, 1f)) / 2f;
    }

    /// <summary>
    /// Whether the front has passed a point, given as tiles across and tiles along from where it started. A body is
    /// caught by its edge, so it counts from <paramref name="reach"/> tiles outside the wave.
    /// </summary>
    public static bool Passed(Vector2 point, float life, float reach = 0.25f)
    {
        var front = Front(life);
        if (point.Y <= 0f || point.Y > Length || MathF.Abs(point.X) > Half(point.Y) + reach)
            return false;

        var across = Math.Clamp(MathF.Abs(point.X) / Half(front), 0f, 1f);
        var hang = Math.Min(1.25f, front * 0.36f) * (1f - MathF.Sqrt(1f - 0.9f * across * across)) / 0.684f;
        return point.Y - reach <= front - hang;
    }
}
