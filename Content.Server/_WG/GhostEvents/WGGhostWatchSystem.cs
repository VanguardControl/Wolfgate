using Content.Server._WG.Ghost;
using Content.Server.Administration.Managers;
using Content.Shared._WG.GhostEvents;
using Content.Shared.Ghost;

namespace Content.Server._WG.GhostEvents;

/// <summary>Tells the auto-observers what is going on. Where they go is their own client's business.</summary>
public sealed partial class WGGhostWatchSystem : EntitySystem
{
    [Dependency] private GhostOrbitSystem _orbit = default!;
    [Dependency] private IAdminManager _admin = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGGhostWatchRequestEvent>(OnRequest);
    }

    private void OnRequest(WGGhostWatchRequestEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { Valid: true } viewer && HasComp<GhostComponent>(viewer))
            RaiseNetworkEvent(new WGGhostWatchEventsEvent(_orbit.WatchRows(_admin.IsAdmin(viewer))), args.SenderSession.Channel);
    }
}
