using Content.Shared._WG.Psionics;

namespace Content.Server._WG.Psionics.Fold;

/// <summary>Blink: be at a spot in sight at once, stopping short of anything solid.</summary>
public sealed partial class WGPsionicBlinkStep : WGPsionicEffect
{
    [DataField]
    public float Range = 6f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        var ok = args.EntMan.System<WGPsionicFoldSystem>().Blink(args.User, args.Coords, Range, out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Fetch: somebody who is down is at the psion's side at once.</summary>
public sealed partial class WGPsionicFetchDown : WGPsionicEffect
{
    [DataField]
    public float Range = 20f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        var ok = args.EntMan.System<WGPsionicFoldSystem>().Fetch(args.User, target, Range, out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Entangle: mark one person or loose thing for Swap.</summary>
public sealed partial class WGPsionicEntangleMark : WGPsionicEffect
{
    [DataField]
    public float Seconds = 600f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        var ok = args.EntMan.System<WGPsionicFoldSystem>().Mark(args.User, target, TimeSpan.FromSeconds(Seconds), out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Swap: trade places with what Entangle marked, if it is near enough.</summary>
public sealed partial class WGPsionicSwapPlaces : WGPsionicEffect
{
    [DataField]
    public float Range = 12f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        var ok = args.EntMan.System<WGPsionicFoldSystem>().Swap(args.User, Range, out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Exile: a still wind-up, then the Deep for a while; they come back where they stood, knocked flat and shaking.</summary>
public sealed partial class WGPsionicExileWindUp : WGPsionicEffect
{
    [DataField]
    public float Range = 3f;

    [DataField]
    public float WindUp = 1.5f;

    /// <summary>Time in the Deep, before chrome.</summary>
    [DataField]
    public float Seconds = 10f;

    /// <summary>How long they shake once back.</summary>
    [DataField]
    public float Shake = 4f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        var ok = args.EntMan.System<WGPsionicFoldSystem>().BeginExile(args.User, target, Range,
            TimeSpan.FromSeconds(WindUp), args.Seconds(Seconds), Shake, out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Seam: press a thin place into the floor by hand, keeping still for a while.</summary>
public sealed partial class WGPsionicPressSeam : WGPsionicEffect
{
    [DataField]
    public float Seconds = 3f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        args.EntMan.System<WGPsionicFoldSystem>().BeginSeam(args.User, args.Power.ID, TimeSpan.FromSeconds(Seconds));
        return true;
    }
}

/// <summary>Gate, or Recall with <see cref="SameGrid"/>: a pair of rifts between the psion and their Seam.</summary>
public sealed partial class WGPsionicOpenGate : WGPsionicEffect
{
    [DataField]
    public float Seconds = 20f;

    /// <summary>Only to a Seam on the grid the psion stands on.</summary>
    [DataField]
    public bool SameGrid;

    /// <summary>The interference, out of 100, that keeps it shut at either end.</summary>
    [DataField]
    public int Interference = WGPsionicFoldSystem.GateInterference;

    public override bool Cast(WGPsionicCastArgs args)
    {
        var ok = args.EntMan.System<WGPsionicFoldSystem>().OpenGate(args.User, TimeSpan.FromSeconds(Seconds), SameGrid, out var refusal, Interference);
        args.Refusal = refusal;
        return ok;
    }
}
