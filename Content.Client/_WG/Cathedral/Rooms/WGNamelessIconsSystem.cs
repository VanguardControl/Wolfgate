using Content.Client._WG.Companies;
using Content.Client.Overlays;
using Content.Shared._WG.Cathedral.Rooms;
using Content.Shared.StatusIcon.Components;

namespace Content.Client._WG.Cathedral.Rooms;

/// <summary>Leaves off whatever would be shown over the head of somebody who has no name.</summary>
public sealed partial class WGNamelessIconsSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGNamelessComponent, GetStatusIconsEvent>((Entity<WGNamelessComponent> _, ref GetStatusIconsEvent args) => args.StatusIcons.Clear(),
            after: new[] { typeof(ShowJobIconsSystem), typeof(WGCompanyRankHudSystem) });
    }
}
