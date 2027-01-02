using Content.Shared._WG.Psionics;

namespace Content.Server._WG.Psionics.Mend;

/// <summary>Sounding: reads a body, their own or somebody else's, as a health analyzer would.</summary>
public sealed partial class WGPsionicSoundBody : WGPsionicEffect
{
    /// <summary>How far off, in tiles, the reading goes still.</summary>
    [DataField]
    public float Range = 8f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        args.EntMan.System<WGPsionicSoundingSystem>().Sound(args.User, target, Range);
        return true;
    }
}

/// <summary>Staunch: holds one bleeding part shut for as long as the psion keeps their mind on it.</summary>
public sealed partial class WGPsionicHoldShut : WGPsionicEffect
{
    /// <summary>How far off, in tiles, the hold breaks.</summary>
    [DataField]
    public float Range = 12f;

    /// <summary>Focus spent for each second it is held.</summary>
    [DataField]
    public float Drain = 0.05f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        var ok = args.EntMan.System<WGPsionicStaunchSystem>().Hold(args.User, target, Range, Drain, out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Ease: moves somebody's pain further away, and lets it come back slowly.</summary>
public sealed partial class WGPsionicEasePain : WGPsionicEffect
{
    /// <summary>How much pain it takes off at first. A strong painkiller is about the same.</summary>
    [DataField]
    public float Amount = 45f;

    [DataField]
    public float Seconds = 90f;

    /// <summary>How many times as fast the pain itself fades meanwhile.</summary>
    [DataField]
    public float Recovery = 3f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        var ok = args.EntMan.System<WGPsionicMendSystem>().Ease(target, Amount, TimeSpan.FromSeconds(Seconds), Recovery, out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Quicken: hurries on whatever a body does to heal itself.</summary>
public sealed partial class WGPsionicQuickenBody : WGPsionicEffect
{
    [DataField]
    public float Seconds = 120f;

    [DataField]
    public WGPsionicQuickenRates Rates = new();

    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.Target is { } target
            && args.EntMan.System<WGPsionicQuickenSystem>().Quicken(target, TimeSpan.FromSeconds(Seconds), Rates);
    }
}

/// <summary>What Quicken gives a body each second, the same for everybody of flesh.</summary>
[DataDefinition]
public sealed partial class WGPsionicQuickenRates
{
    /// <summary>What it takes off cuts, bruises and burns.</summary>
    [DataField]
    public float Wounds = 0.25f;

    /// <summary>Units of blood.</summary>
    [DataField]
    public float Blood = 1f;

    /// <summary>Poison it clears.</summary>
    [DataField]
    public float Poison = 0.25f;

    /// <summary>What it gives back to every organ that isn't past saving.</summary>
    [DataField]
    public float Organs = 0.03f;

    /// <summary>What it costs, in food and in water.</summary>
    [DataField]
    public float Appetite = 0.25f;
}

/// <summary>Transference: somebody's worst wound closes, and opens on the psion at half the size.</summary>
public sealed partial class WGPsionicTakeWound : WGPsionicEffect
{
    /// <summary>How much of the wound the psion takes, and the most of it they can.</summary>
    [DataField]
    public float Share = 0.5f;

    [DataField]
    public float Most = 40f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        var ok = args.EntMan.System<WGPsionicMendSystem>().Transfer(args.User, target, Share, Most, out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Harbour: nobody near the psion dies while they stand there and hold it.</summary>
public sealed partial class WGPsionicOpenHarbour : WGPsionicEffect
{
    /// <summary>How far it reaches, in tiles.</summary>
    [DataField]
    public float Radius = 6f;

    [DataField]
    public float Seconds = 30f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        args.EntMan.System<WGPsionicHarbourSystem>().Open(args.User, Radius, TimeSpan.FromSeconds(Seconds), args.Colour);
        return true;
    }
}
