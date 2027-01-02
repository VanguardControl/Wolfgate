using Content.Shared.Ghost;
using Robust.Shared.Player;

namespace Content.Server._WG.Cleanup;

/// <summary>Remembers the bodies players have been in, and keeps the hull each of them was first played on.</summary>
public sealed partial class WGPlayedBodySystem : EntitySystem
{
    [Dependency] private WGHullSweepSystem _hullSweep = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (HasComp<GhostComponent>(args.Entity) || HasComp<WGPlayedBodyComponent>(args.Entity))
            return;

        AddComp<WGPlayedBodyComponent>(args.Entity);
        if (Transform(args.Entity).GridUid is { } grid)
            _hullSweep.MarkTouched(grid, lasting: true);
    }
}
