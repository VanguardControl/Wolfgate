using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.AsfRescue;

/// <summary>What is wrong with a ship that calls for help, as far as its own systems can tell.</summary>
[Flags, Serializable, NetSerializable]
public enum WGShipTrouble : byte
{
    None = 0,
    Fuel = 1 << 0,
    Power = 1 << 1,
    Engines = 1 << 2,
    Injured = 1 << 3,
    Fire = 1 << 4,
    Hull = 1 << 5,

    /// <summary>What an ASF crew can put right on the spot and be paid for.</summary>
    Fixable = Fuel | Power | Engines | Injured,
}

/// <summary>One standing distress call, as the Watch desk lists it.</summary>
[Serializable, NetSerializable]
public sealed record WGDistressCall
{
    public NetEntity Ship;
    public string Name = "";

    /// <summary>Position in its map, to the nearest hundred metres.</summary>
    public Vector2 Position;

    /// <summary>Kilometres from the desk, or null on another map.</summary>
    public float? Distance;

    /// <summary>When the call went out, or null when nobody knows.</summary>
    public TimeSpan? Since;

    public WGShipTrouble Trouble;

    /// <summary>The ship on its way, as a Watch Officer wrote it down.</summary>
    public string Answering = "";

    /// <summary>A ship no player flies. It pays its own reward, so the ASF adds none.</summary>
    public bool Automated;
}
