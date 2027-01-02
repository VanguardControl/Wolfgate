using System.Numerics;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;

namespace Content.Shared._WG.Cathedral.People;

/// <summary>How somebody in a seat is drawn: under the seat's back or not, the offset in tiles, and whether their feet show.</summary>
public readonly record struct WGSeatedLook(bool Under, Vector2 Offset, bool Feet);

/// <summary>Who is who among the folk of a place, and how they sit. Pure functions, for both sides.</summary>
public static class WGFolk
{
    /// <summary>How many tiles across the numbers of one row of tiles are from those of the next.</summary>
    private const int Row = 7;

    /// <summary>Tiles from the middle of a seat to somebody in it, and what they are higher by in a pew that hides their legs.</summary>
    private const float Sits = 0.05f, Pew = 6f / 32f;

    private const float Pixel = 1f / 32f;

    /// <summary>What turns with a head, besides what is worn on it.</summary>
    private static readonly HashSet<HumanoidVisualLayers> Head = new()
    {
        HumanoidVisualLayers.Head,
        HumanoidVisualLayers.Snout,
        HumanoidVisualLayers.Eyes,
        HumanoidVisualLayers.Hair,
        HumanoidVisualLayers.FacialHair,
        HumanoidVisualLayers.HeadSide,
        HumanoidVisualLayers.HeadTop,
    };

    /// <summary>What is worn on a head and turns with it.</summary>
    public static readonly string[] HeadSlots = { "head", "mask", "eyes", "ears" };

    /// <summary>Which of so many a number is, whatever it is.</summary>
    public static int Of(int number, int count)
    {
        return count <= 0 ? 0 : (number % count + count) % count;
    }

    /// <summary>Which of so many belongs to a tile: nobody beside, before or behind them is the same.</summary>
    public static int At(Vector2i tile, int count) => Of(tile.X + Row * tile.Y, count);

    /// <summary>How slow somebody is to turn their head, 0 to 1. Those who sit side by side aren't slow one after the other.</summary>
    public static float Late(int number) => WGCathedralSight.Share(number, 5003);

    /// <summary>Whether a part of a body turns with the head.</summary>
    public static bool IsHead(HumanoidVisualLayers layer) => Head.Contains(layer);

    /// <summary>How somebody sits in a seat that faces a way on the screen. Lift is in pixels.</summary>
    public static WGSeatedLook Seated(Direction faces, int lift = 0)
    {
        return faces == Direction.North
            ? new WGSeatedLook(true, new Vector2(0f, Pew + lift * Pixel), false)
            : new WGSeatedLook(false, faces.ToVec() * Sits, true);
    }

    /// <summary>Somebody's looks once the washer has seen to them: neither hair nor beard.</summary>
    public static HumanoidCharacterProfile Shaved(HumanoidCharacterProfile profile)
    {
        return profile.WithCharacterAppearance(profile.Appearance
            .WithHairStyleName(HairStyles.DefaultHairStyle)
            .WithFacialHairStyleName(HairStyles.DefaultFacialHairStyle));
    }
}
