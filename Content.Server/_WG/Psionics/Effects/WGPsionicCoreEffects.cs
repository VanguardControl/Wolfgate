using Content.Shared._WG.Psionics;

namespace Content.Server._WG.Psionics.Effects;

/// <summary>Be Still: go still and draw, or stop.</summary>
public sealed partial class WGPsionicBeStill : WGPsionicEffect
{
    public override bool Cast(WGPsionicCastArgs args)
    {
        args.EntMan.System<WGPsionicsSystem>().ToggleStill((args.User, args.Psion));
        return true;
    }
}

/// <summary>Overdraw: let the next power borrow Holds, or take that back.</summary>
public sealed partial class WGPsionicArmOverdraw : WGPsionicEffect
{
    public override bool Cast(WGPsionicCastArgs args)
    {
        args.EntMan.System<WGPsionicsSystem>().ToggleOverdraw((args.User, args.Psion));
        return true;
    }
}
