using Content.Shared._WG.Psionics;
using Content.Shared.Damage;

namespace Content.Server._WG.Psionics.Kinesis;

/// <summary>Grip: hold a loose object at the cursor, swing it, fling it. Bigger things as the psion goes deeper.</summary>
public sealed partial class WGPsionicGrip : WGPsionicEffect
{
    /// <summary>The heaviest thing it holds at each primary depth, from depth 1, in kilograms. A person lying down is never too heavy.</summary>
    [DataField]
    public List<float> MaxMass = new() { 10f, 25f, 50f, 120f };

    /// <summary>Holds drained each second while it is held.</summary>
    [DataField]
    public float Drain = 0.125f;

    [DataField]
    public float Range = 6f;

    [DataField]
    public float MaxSpeed = 12f;

    [DataField]
    public float ThrowThreshold = 4f;

    /// <summary>Blunt damage a flung object does before its mass counts.</summary>
    [DataField]
    public float ImpactBase = 2f;

    /// <summary>Blunt damage for each root of a kilogram it weighs.</summary>
    [DataField]
    public float ImpactPerRoot = 3f;

    [DataField]
    public float ImpactMax = 30f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.EntMan.System<WGPsionicKinesisSystem>().Grip(args, this);
    }
}

/// <summary>Phantom Hand: a missing arm or leg works again for as long as the psion holds it there.</summary>
public sealed partial class WGPsionicPhantomLimb : WGPsionicEffect
{
    [DataField]
    public float Range = 12f;

    /// <summary>Holds drained each second while it is held.</summary>
    [DataField]
    public float Drain = 0.05f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        var ok = args.EntMan.System<WGPsionicPhantomLimbSystem>().Hold(args.User, target, Range, Drain, args.Colour, out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Pull: yank one person to the psion's feet and knock them down.</summary>
public sealed partial class WGPsionicPull : WGPsionicEffect
{
    [DataField]
    public float Knockdown = 2f;

    [DataField]
    public float Speed = 12f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.EntMan.System<WGPsionicKinesisSystem>().Pull(args, args.Seconds(Knockdown), Speed);
    }
}

/// <summary>
/// Wrest: on a person, the weapon in their hand comes to the psion's. On a spot, one weapon for each Hold spent
/// beyond the second, from the armed people nearest it, thrown at the psion's feet.
/// </summary>
public sealed partial class WGPsionicWrest : WGPsionicEffect
{
    [DataField]
    public float Radius = 4f;

    /// <summary>A held melee weapon counts if it hits at least this hard. Guns always count.</summary>
    [DataField]
    public float MeleeMinimum = 8f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.EntMan.System<WGPsionicKinesisSystem>().Wrest(args, Radius, MeleeMinimum);
    }
}

/// <summary>Lift: one person raised off the floor, helpless, for as long as the psion holds them.</summary>
public sealed partial class WGPsionicLift : WGPsionicEffect
{
    [DataField]
    public float Seconds = 4f;

    [DataField]
    public float Range = 12f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.EntMan.System<WGPsionicKinesisSystem>().Lift(args, args.Seconds(Seconds), Range);
    }
}

/// <summary>Slam: a person driven into the floor. Somebody who isn't lifted yet is lifted first.</summary>
public sealed partial class WGPsionicSlam : WGPsionicEffect
{
    [DataField]
    public float Damage = 15f;

    [DataField]
    public float Knockdown = 4f;

    /// <summary>Seconds somebody it had to lift hangs there before coming down.</summary>
    [DataField]
    public float Delay = 0.6f;

    /// <summary>How far off, in tiles, it loses hold of them.</summary>
    [DataField]
    public float Range = 12f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.EntMan.System<WGPsionicKinesisSystem>().Slam(args, this);
    }
}

/// <summary>Throw: the lifted person thrown at a spot, down on their back.</summary>
public sealed partial class WGPsionicThrow : WGPsionicEffect
{
    [DataField]
    public float Speed = 12f;

    /// <summary>The furthest they are thrown, in tiles.</summary>
    [DataField]
    public float Distance = 8f;

    /// <summary>How long they stay down, and whoever they hit with them.</summary>
    [DataField]
    public float Knockdown = 2.5f;

    /// <summary>What hitting something solid does to them. Hitting somebody does it to both.</summary>
    [DataField]
    public DamageSpecifier Collision = new();

    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.EntMan.System<WGPsionicKinesisSystem>().Throw(args, this);
    }
}

/// <summary>Crush: one person pinned flat, blunt damage climbing every second while the psion holds still.</summary>
public sealed partial class WGPsionicCrush : WGPsionicEffect
{
    [DataField]
    public float Seconds = 8f;

    [DataField]
    public float Range = 12f;

    /// <summary>Blunt damage on the first second.</summary>
    [DataField]
    public float Start = 3f;

    /// <summary>What each further second adds.</summary>
    [DataField]
    public float Step = 1f;

    [DataField]
    public float Max = 10f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.EntMan.System<WGPsionicKinesisSystem>().Crush(args, this);
    }
}
