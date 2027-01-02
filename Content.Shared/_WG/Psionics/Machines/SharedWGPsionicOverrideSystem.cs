using Content.Shared.Interaction;

namespace Content.Shared._WG.Psionics.Machines;

/// <summary>Keeps the window of a console a psion works from across the room open to them, on both sides.</summary>
public abstract partial class SharedWGPsionicOverrideSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BoundUserInterfaceCheckRangeEvent>(OnCheckRange, after: new[] { typeof(SharedInteractionSystem) });
    }

    private void OnCheckRange(ref BoundUserInterfaceCheckRangeEvent args)
    {
        if (args.Result == BoundUserInterfaceRangeResult.Fail
            && TryComp<WGPsionicOverridingComponent>(args.Actor, out var over) && over.Target == args.Target)
            args.Result = BoundUserInterfaceRangeResult.Pass;
    }
}
