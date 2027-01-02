using Content.Server._WG.Psionics.Hooks;
using Content.Shared._WG.Psionics;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Hush;

/// <summary>Hush: takes one person's voice for a while.</summary>
public sealed partial class WGPsionicTakeVoice : WGPsionicEffect
{
    /// <summary>How long the voice is gone, before anything in their body shortens it.</summary>
    [DataField]
    public float Seconds = 30f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target || target == args.User)
            return false;

        var ok = args.EntMan.System<WGPsionicStolenVoiceSystem>().Steal(args.User, target, args.Seconds(Seconds), out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Lull: asks one person whether they will sleep.</summary>
public sealed partial class WGPsionicAskLull : WGPsionicEffect
{
    /// <summary>How long they are too deep to wake for a surgeon.</summary>
    [DataField]
    public float Seconds = 300f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        var ok = args.EntMan.System<WGPsionicLullSystem>().Ask(args.User, target, TimeSpan.FromSeconds(Seconds), args.Spent, out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Stillwater and Dead Air: raises a silence at the chosen spot, or round the psion.</summary>
public sealed partial class WGPsionicRaiseSilence : WGPsionicEffect
{
    /// <summary>The silence to raise. Its size, its cracks and what it does to those inside are its own.</summary>
    [DataField(required: true)]
    public EntProtoId Field;

    [DataField]
    public float Seconds = 15f;

    /// <summary>Raised round the psion and carried with them, rather than left at a spot.</summary>
    [DataField]
    public bool OnSelf;

    public override bool Cast(WGPsionicCastArgs args)
    {
        var silence = args.EntMan.System<WGPsionicSilenceSystem>();
        var time = TimeSpan.FromSeconds(Seconds);
        if (OnSelf)
            return silence.RaiseAround(Field, args.User, time, args.User, args.Colour) != null;

        var at = args.EntMan.System<SharedTransformSystem>().ToMapCoordinates(args.Coords);
        return silence.Raise(Field, at, time, args.User, args.Colour) != null;
    }
}

/// <summary>Throw Voice: what the psion says out loud comes from the chosen spot for a while.</summary>
public sealed partial class WGPsionicThrowVoice : WGPsionicEffect
{
    [DataField]
    public float Seconds = 20f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        var ok = args.EntMan.System<WGPsionicVoiceSystem>().Throw(args.User, args.Coords, TimeSpan.FromSeconds(Seconds), out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Severance: cuts one person off from every channel, or everyone near a spot.</summary>
public sealed partial class WGPsionicSever : WGPsionicEffect
{
    [DataField]
    public float Seconds = 45f;

    /// <summary>How far from a spot it reaches, in tiles.</summary>
    [DataField]
    public float Radius = 3f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        var severance = args.EntMan.System<WGPsionicSeveranceSystem>();
        if (args.Target is { } target && target != args.User && args.EntMan.System<WGPsionicBodyHooks>().IsLivingMind(target))
        {
            severance.Sever(target, args.Seconds(Seconds));
            return true;
        }

        var at = args.EntMan.System<SharedTransformSystem>().ToMapCoordinates(args.Coords);
        if (severance.SeverAround(at, Radius, Seconds, args.User) > 0)
            return true;

        args.Refusal = Loc.GetString("wg-psionics-severance-nobody");
        return false;
    }
}
