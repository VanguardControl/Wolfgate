using Content.Shared._WG.Psionics;
using Content.Shared.Damage;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Keystones;

/// <summary>Tempest: rain over a square that warns, then strikes.</summary>
public sealed partial class WGPsionicTempest : WGPsionicEffect
{
    /// <summary>The rank it takes, so nobody shallower can borrow their way to it.</summary>
    [DataField]
    public int Rank = 6;

    [DataField]
    public EntProtoId Prototype = "WGPsionicTempestStorm";

    /// <summary>Seconds after it begins that each strike lands. The sprite is drawn to these.</summary>
    [DataField]
    public List<float> Strikes = new() { 0.5f, 1f, 1.5f, 2f, 2.5f, 3f };

    [DataField]
    public float Half = 2.5f;

    [DataField]
    public float Knockdown = 1.5f;

    /// <summary>What one strike does to each person under it.</summary>
    [DataField(required: true)]
    public DamageSpecifier Damage = new();

    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.EntMan.System<WGPsionicCelestialSystem>().Tempest(args, this);
    }
}

/// <summary>King Tide: one widening wave that shoves everything loose in front of the Esper.</summary>
public sealed partial class WGPsionicKingTide : WGPsionicEffect
{
    [DataField]
    public int Rank = 6;

    [DataField]
    public EntProtoId Prototype = "WGPsionicKingTideWave";

    /// <summary>How long the front takes to run its seven tiles. The sprite is drawn to this.</summary>
    [DataField]
    public float Seconds = 1.5f;

    [DataField]
    public float Speed = 14f;

    [DataField]
    public float Distance = 6f;

    [DataField]
    public float Knockdown = 2f;

    /// <summary>What being thrown into something solid does.</summary>
    [DataField(required: true)]
    public DamageSpecifier Collision = new();

    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.EntMan.System<WGPsionicCelestialSystem>().KingTide(args, this);
    }
}
