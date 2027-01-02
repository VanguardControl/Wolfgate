using System.Numerics;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Land;

/// <summary>On every level of the Shard: where its church stands, how far the world reaches and how its chapels lie.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGCathedralLayerComponent : Component
{
    /// <summary>The middle of the church, in the level's frame.</summary>
    [DataField, AutoNetworkedField]
    public Vector2 Centre;

    /// <summary>The world's radius in tiles.</summary>
    [DataField, AutoNetworkedField]
    public float Radius;

    /// <summary>The chapels' bearings from the church, going round one way: where the hand comes to rest.</summary>
    [DataField, AutoNetworkedField]
    public List<float> Bearings = new();

    /// <summary>The level is the ground.</summary>
    [DataField, AutoNetworkedField]
    public bool Ground;

    /// <summary>The alarm has been rung: every light of the world's own is red.</summary>
    [DataField, AutoNetworkedField]
    public bool Alarm;

    /// <summary>The chapels whose law doesn't hold, a bit for each <see cref="WGCathedralChapelKind"/>. It changes just before a stroke.</summary>
    [DataField, AutoNetworkedField]
    public byte Lapsed;

    /// <summary>How much is left of each chapel, 0 to 1, by <see cref="WGCathedralChapelKind"/>; empty while there are none.</summary>
    [DataField, AutoNetworkedField]
    public List<float> Whole = new();

    /// <summary>How many of the pews are filled, 0 to 1. The more there are, the further the hymn carries.</summary>
    [DataField, AutoNetworkedField]
    public float Filled = WGCathedralNave.AtFirst / (float) WGCathedralNave.Seats;

    /// <summary>The sides of the choir that nobody leads any more, and that don't sing.</summary>
    [DataField, AutoNetworkedField]
    public WGChoirSides Silent;

    /// <summary>One hand does the work of two in the nave, where the stroke comes three times in a breath.</summary>
    [DataField, AutoNetworkedField]
    public bool Quick;

    /// <summary>When somebody last rang the bell in the ringer's place. Everyone stands still then as they do on the stroke.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan? Rung;

    /// <summary>When those in the nave began to sing the chord that is always left to the bell.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan? Close;

    /// <summary>The feast it keeps, from when it rises until it sinks.</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<WGCathedralFeastPrototype>? Feast;

    /// <summary>How many wait in the close to be asked in: one for each name on the Wall.</summary>
    [DataField, AutoNetworkedField]
    public int Standing;

    /// <summary>The places among them that nobody stands in any more, in order. They have gone in, or home.</summary>
    [DataField, AutoNetworkedField]
    public List<int> Empty = new();

    /// <summary>One third of the road that begins again for whoever runs on it: how far it goes each way. Zero where there is none.</summary>
    [DataField, AutoNetworkedField]
    public Vector2i LongRoad;

    /// <summary>The level is under the ground, where no wind comes.</summary>
    [DataField, AutoNetworkedField]
    public bool Under;

    /// <summary>Whether the law that a chapel keeps holds.</summary>
    public bool Keeps(WGCathedralChapelKind kind) => (Lapsed & 1 << (int) kind) == 0;

    /// <summary>None of the six is kept: it is only a place.</summary>
    public bool Still => Lapsed == 0b111111;

    /// <summary>Whether everyone stands still: it is the stroke and somebody has rung for it, or has rung by hand at some other time.</summary>
    public bool Held(TimeSpan now)
    {
        return Keeps(WGCathedralChapelKind.Belfry) && WGCathedralBreath.Held(WGCathedralBreath.At(now)) || WGCathedralBreath.Since(Rung, now) != null;
    }

    /// <summary>The same for a place, measured from the middle of the church: the nave can have strokes of its own.</summary>
    public bool Held(Vector2 at, TimeSpan now) => Held(now) || Quick && Ground && WGCathedralNave.Contains(at) && WGCathedralNave.Held(now);

    /// <summary>Whether the nave is singing the close.</summary>
    public bool Closes(TimeSpan now) => Close is { } began && now >= began && now < began + WGCathedralNave.Close;

    /// <summary>How much is left of a chapel.</summary>
    public float Left(WGCathedralChapelKind kind) => (int) kind < Whole.Count ? Whole[(int) kind] : 1f;
}

/// <summary>The two sides of a choir, as they are seen from the pews.</summary>
[Flags, Serializable, NetSerializable]
public enum WGChoirSides : byte
{
    None = 0,

    /// <summary>The tenors and sopranos.</summary>
    Left = 1 << 0,

    /// <summary>The basses and altos.</summary>
    Right = 1 << 1,
    Both = Left | Right,
}
