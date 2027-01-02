using Content.Shared._WG.Psionics;

namespace Content.Server._WG.Psionics.Undertow;

/// <summary>Look: turn the view over to the Undertow, or back.</summary>
public sealed partial class WGPsionicLook : WGPsionicEffect
{
    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.EntMan.System<WGPsionicUndertowSystem>().ToggleLook(args.User);
    }
}

/// <summary>Sink: step half out of the world. Rising is handled before the gate charges for it.</summary>
public sealed partial class WGPsionicSink : WGPsionicEffect
{
    public override bool Cast(WGPsionicCastArgs args)
    {
        var sunk = args.EntMan.System<WGPsionicUndertowSystem>().TrySink(args.User, out var refusal);
        args.Refusal = refusal;
        return sunk;
    }
}
