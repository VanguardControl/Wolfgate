using Content.Shared._WG.Psionics;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Stasis;

/// <summary>Catch: for a moment, the next shot or beam at the psion stops a hand's breadth away.</summary>
public sealed partial class WGPsionicCatch : WGPsionicEffect
{
    /// <summary>How long Catch waits for a shot.</summary>
    [DataField]
    public float Seconds = 2f;

    /// <summary>How long a caught round hangs before it drops.</summary>
    [DataField]
    public float Hang = 2f;

    [DataField]
    public float Radius = 0.6f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        args.EntMan.System<WGPsionicStasisSystem>().Catch(args.User, args.Colour,
            TimeSpan.FromSeconds(Seconds), TimeSpan.FromSeconds(Hang), Radius);
        return true;
    }
}

/// <summary>Keep: one severed limb or dead body goes no further off for a while.</summary>
public sealed partial class WGPsionicKeepFresh : WGPsionicEffect
{
    [DataField]
    public float Seconds = 600f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        var ok = args.EntMan.System<WGPsionicKeepSystem>().Keep(target, TimeSpan.FromSeconds(Seconds), out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Barrier: a shell of hexes round the psion that soaks shot and thrown damage, then shatters.</summary>
public sealed partial class WGPsionicRaiseBarrier : WGPsionicEffect
{
    [DataField]
    public float Seconds = 20f;

    /// <summary>Damage the shell soaks before it breaks.</summary>
    [DataField]
    public float Amount = 150f;

    [DataField]
    public float Radius = 0.8f;

    /// <summary>What a blast's damage is multiplied by against the shell.</summary>
    [DataField]
    public float ExplosionFactor = 4f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        args.EntMan.System<WGPsionicStasisSystem>().RaiseBarrier(args.User, args.Colour,
            TimeSpan.FromSeconds(Seconds), Amount, Radius, ExplosionFactor);
        return true;
    }
}

/// <summary>Ward: a still pane across an opening that air can't cross.</summary>
public sealed partial class WGPsionicRaiseWard : WGPsionicEffect
{
    [DataField]
    public float Seconds = 120f;

    /// <summary>The widest opening it closes, in tiles.</summary>
    [DataField]
    public int Widest = 5;

    public override bool Cast(WGPsionicCastArgs args)
    {
        var ok = args.EntMan.System<WGPsionicWardSystem>().Raise(args.User, args.Coords, TimeSpan.FromSeconds(Seconds), Widest,
            args.Colour, out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Not Yet: the psion's own Barrier will hold for one hit more than it should, and cost them for it.</summary>
public sealed partial class WGPsionicNotYet : WGPsionicEffect
{
    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.EntMan.System<WGPsionicStasisSystem>().Brace(args.User))
            return true;

        args.Refusal = Loc.GetString("wg-psionics-stasis-no-barrier");
        return false;
    }
}

/// <summary>Hold: freezes one person or object. On the dying it lasts far longer and slows their decline.</summary>
public sealed partial class WGPsionicHold : WGPsionicEffect
{
    [DataField]
    public float Seconds = 4f;

    [DataField]
    public float DyingSeconds = 60f;

    /// <summary>How many times slower the dying bleed and metabolise while held.</summary>
    [DataField]
    public float Metabolism = 30f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target || target == args.User)
            return false;

        var stasis = args.EntMan.System<WGPsionicStasisSystem>();
        if (stasis.IsDying(target))
            stasis.Hold(target, args.Colour, TimeSpan.FromSeconds(DyingSeconds * MathF.Max(1f, args.Scale)), args.User, true, Metabolism);
        else
            stasis.Hold(target, args.Colour, args.Seconds(Seconds), args.User);

        return true;
    }
}

/// <summary>Stop: a dome at the psion's feet where every round that enters hangs in the air.</summary>
public sealed partial class WGPsionicStop : WGPsionicEffect
{
    [DataField]
    public EntProtoId Field = "WGPsionicStopField";

    [DataField]
    public float Seconds = 10f;

    [DataField]
    public float Radius = 2f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        args.EntMan.System<WGPsionicStasisSystem>().RaiseStop(args.User, Field, TimeSpan.FromSeconds(Seconds), Radius, args.Colour);
        return true;
    }
}

/// <summary>Return: ends the psion's dome and throws every round it held back the way it came.</summary>
public sealed partial class WGPsionicReturn : WGPsionicEffect
{
    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.EntMan.System<WGPsionicStasisSystem>().Return(args.User))
            return true;

        args.Refusal = Loc.GetString("wg-psionics-stasis-no-dome");
        return false;
    }
}
