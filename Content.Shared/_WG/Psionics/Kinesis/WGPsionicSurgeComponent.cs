using Content.Shared.Damage;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Psionics.Kinesis;

/// <summary>
/// A Surge on its way out, or an Ebb on its way back. It stands where the wave begins and looks along it, and each half-tile
/// lane knows how far it can run before a wall. Everyone who can see it draws it from this.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPsionicSurgeComponent : Component
{
    /// <summary>It runs from the far end to the Esper, and brings things along.</summary>
    [DataField, AutoNetworkedField]
    public bool Ebb;

    /// <summary>Tiles each lane runs, from the wave's right to its left.</summary>
    [DataField, AutoNetworkedField]
    public List<float> Reaches = new();

    /// <summary>Tiles from the Esper to the far end.</summary>
    [DataField, AutoNetworkedField]
    public float Length = 8f;

    /// <summary>Tiles the front covers in a second.</summary>
    [DataField, AutoNetworkedField]
    public float Speed = 10f;

    [DataField, AutoNetworkedField]
    public Color Colour = WGPsionics.FieldBlue;

    /// <summary>When this client first saw it.</summary>
    public TimeSpan Seen;

    // Server only from here.

    [DataField]
    public EntityUid Psion;

    /// <summary>Seconds it has run.</summary>
    [DataField]
    public float Age;

    /// <summary>Tiles it flings what is right in front of the Esper, and what is at the far end.</summary>
    [DataField]
    public float Near = 4f;

    [DataField]
    public float Far = 2f;

    /// <summary>Tiles a second for whatever it has hold of.</summary>
    [DataField]
    public float Throw = 10f;

    [DataField]
    public float Knockdown = 2f;

    /// <summary>What being flung into something solid does.</summary>
    [DataField]
    public DamageSpecifier Collision = new();

    public readonly HashSet<EntityUid> Struck = new();
}

/// <summary>The shape of a Surge: three tiles wide, in half-tile lanes.</summary>
public static class WGPsionicSurgeShape
{
    public const int Lanes = 6;
    public const float LaneWidth = 0.5f;
    public const float Half = Lanes * LaneWidth / 2f;

    /// <summary>A body is caught by its edge, this far outside.</summary>
    private const float Edge = 0.25f;

    /// <summary>The middle of a lane, in tiles to the left of the middle of the wave.</summary>
    public static float Middle(int lane)
    {
        return (lane + 0.5f) * LaneWidth - Half;
    }

    /// <summary>
    /// How far to one side the wave moves over to fill the way ahead, so somebody walking along the wall of a corridor still
    /// sends it down the whole of it. The Esper always stands inside it.
    /// </summary>
    public static float Shift(float left, float right)
    {
        var shift = left + right >= Half * 2f ? Math.Clamp(0f, Half - right, left - Half) : (left - right) / 2f;
        return Math.Clamp(shift, Edge - Half, Half - Edge);
    }

    /// <summary>
    /// Whether the front has reached a point, given as tiles to the left and tiles ahead, once it has run this many tiles.
    /// </summary>
    public static bool Reached(WGPsionicSurgeComponent wave, float left, float ahead, float run)
    {
        if (ahead <= 0f || ahead > wave.Length || MathF.Abs(left) > Half + Edge || wave.Reaches.Count != Lanes)
            return false;

        var lane = Math.Clamp((int) MathF.Floor((left + Half) / LaneWidth), 0, Lanes - 1);
        return ahead <= wave.Reaches[lane] + Edge && (wave.Ebb ? ahead >= wave.Length - run : ahead <= run);
    }
}
