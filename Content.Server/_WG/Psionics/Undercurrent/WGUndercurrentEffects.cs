using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Undercurrent;

namespace Content.Server._WG.Psionics.Undercurrent;

/// <summary>Reach: settle on one person, or let go of them.</summary>
public sealed partial class WGPsionicReachOut : WGPsionicEffect
{
    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        var reached = args.EntMan.System<WGUndercurrentSystem>().Reach((args.User, args.Psion), target, out var refusal);
        args.Refusal = refusal;
        return reached;
    }
}

/// <summary>Opens the psion's picker for one Undercurrent power, on the person they have reached.</summary>
public sealed partial class WGPsionicUndercurrentPick : WGPsionicEffect
{
    [DataField(required: true)]
    public WGUndercurrentKind Kind;

    public override bool Cast(WGPsionicCastArgs args)
    {
        var opened = args.EntMan.System<WGUndercurrentSystem>().OpenPicker((args.User, args.Psion), Kind, out var refusal);
        args.Refusal = refusal;
        return opened;
    }
}
