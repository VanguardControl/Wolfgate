using Content.Shared._WG.Psionics;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Echo;

/// <summary>Read: marks one person, whose light the psion sees wherever they go while they Look.</summary>
public sealed partial class WGPsionicMarkMind : WGPsionicEffect
{
    [DataField]
    public float Seconds = 60f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target || target == args.User)
            return false;

        args.EntMan.System<WGPsionicReadSystem>().Mark(args.User, target, TimeSpan.FromSeconds(Seconds));
        return true;
    }
}

/// <summary>Vigil: asks one person whether the psion may keep an eye on them.</summary>
public sealed partial class WGPsionicAskVigil : WGPsionicEffect
{
    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        var ok = args.EntMan.System<WGPsionicVigilSystem>().Ask(args.User, target, args.Spent, out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Echo of the Dead: what was last said where somebody died.</summary>
public sealed partial class WGPsionicListenBack : WGPsionicEffect
{
    /// <summary>How near the spot, in tiles, they have to have died.</summary>
    [DataField]
    public float Reach = 2f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.EntMan.System<WGPsionicLastWordsSystem>().Listen(args.User, args.Coords, Reach))
            return true;

        args.Refusal = Loc.GetString("wg-psionics-last-words-none");
        return false;
    }
}

/// <summary>Unobserved: step to a spot nobody is watching, while nobody is watching you.</summary>
public sealed partial class WGPsionicStepUnobserved : WGPsionicEffect
{
    /// <summary>How far, in tiles, the spot may be.</summary>
    [DataField]
    public float Range = 8f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        var system = args.EntMan.System<WGPsionicUnobservedSystem>();
        if (system.TryStep(args.User, args.Coords, Range, out var refusal))
            return true;

        args.Refusal = refusal;
        return false;
    }
}

/// <summary>Dread: changes one target’s screen, hearing and hands.</summary>
public sealed partial class WGPsionicDread : WGPsionicEffect
{
    [DataField]
    public float Seconds = 20f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target || target == args.User)
            return false;

        args.EntMan.System<WGPsionicDreadSystem>().Dread(target, args.Seconds(Seconds));
        return true;
    }
}

/// <summary>Summon: calls an Angler up out of the Undertow, bound to the psion.</summary>
public sealed partial class WGPsionicSummonAngler : WGPsionicEffect
{
    [DataField]
    public EntProtoId Angler = "MobWGPsionicAngler";

    [DataField]
    public float Seconds = 180f;

    /// <summary>How long ghosts are offered it before the NPC keeps it.</summary>
    [DataField]
    public float OfferSeconds = 10f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        var system = args.EntMan.System<WGPsionicAnglerSystem>();
        if (system.Summon(args.User, args.Coords, Angler, TimeSpan.FromSeconds(Seconds), TimeSpan.FromSeconds(OfferSeconds), args.Colour, out var refusal) != null)
            return true;

        args.Refusal = refusal;
        return false;
    }
}
