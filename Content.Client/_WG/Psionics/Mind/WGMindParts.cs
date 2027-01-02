using System.Numerics;
using Content.Client._WG.Psionics.Wheel;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Perception;
using Robust.Client.Graphics;

namespace Content.Client._WG.Psionics.Mind;

/// <summary>What an Esper is listening for in the room.</summary>
public enum WGMindListen : byte
{
    Everything,
    Power,
    Warmth,
    Iron,
    Cracks,
    Movement,
    People,
}

/// <summary>What kind of thing the pointer can rest on.</summary>
public enum WGMindSpotKind : byte
{
    Body,
    Contact,
    Person,
    Esper,
    Mind,
    Echo,
    Power,
    Rank,
    Shrine,
    Hue,
    Cat,
    Lantern,
}

/// <summary>Something in the picture that answers to the pointer, by its middle and half its size in game pixels.</summary>
public sealed class WGMindSpot
{
    public required WGMindSpotKind Kind;
    public required Vector2 At;
    public Vector2 Half = new(16f);
    public int Index;
    public EntityUid Entity;
    public WGMindGlyph? Glyph;
    public WGFieldBand Bands;
    public byte Strength;
    public Color Colour = Color.White;

    /// <summary>How fast its light beats.</summary>
    public float Beat = 1f;
    public bool Hollow;
    public bool Marked;

    /// <summary>Whether this is the same thing as another frame's spot.</summary>
    public bool Same(WGMindSpot other)
    {
        return Kind == other.Kind && Index == other.Index && Entity == other.Entity && Glyph?.Power?.ID == other.Glyph?.Power?.ID
               && Glyph?.Seat == other.Glyph?.Seat;
    }

    public bool Covers(Vector2 at)
    {
        return Math.Abs(at.X - At.X) <= Half.X && Math.Abs(at.Y - At.Y) <= Half.Y;
    }
}

/// <summary>One power as the mind shows it, or a place that is still empty.</summary>
public sealed class WGMindGlyph
{
    public required WGMindSeat Seat;
    public WGPsionicPowerPrototype? Power;
    public WGPsionicWheelCell Cell = new();
    public Texture? Sign;
    public bool Usable;

    /// <summary>It is at work now.</summary>
    public bool Lit;

    /// <summary>The reflex it is on, 1 to 4, or 0.</summary>
    public int Reflex;

    /// <summary>What is left of its cooldown, 0 to 1.</summary>
    public float Cooling;
    public int CoolingSeconds;
}

/// <summary>A light of Focus on its way somewhere.</summary>
public sealed class WGMindFlight
{
    public Vector2 From;
    public Vector2 To;

    /// <summary>How far along it is, 0 to 1. Under 0 it has yet to leave.</summary>
    public float Done;
    public bool Borrowed;
    public bool Inward;
}
