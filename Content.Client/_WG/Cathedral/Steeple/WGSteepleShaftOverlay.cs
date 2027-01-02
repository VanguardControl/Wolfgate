using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.Cathedral.Land;
using Robust.Client.Graphics;
using Robust.Shared.Enums;

namespace Content.Client._WG.Cathedral.Steeple;

/// <summary>Keeps the clouds out of the steeple. They are drawn over all that is below their level, so its shaft would be full of them.</summary>
public sealed partial class WGSteepleShaftOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    public WGSteepleShaftOverlay()
    {
        IoCManager.InjectDependencies(this);
        // Over the sky.
        ZIndex = 5;
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _entities.HasComponent<CEZCloudLayerComponent>(args.MapUid);
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_entities.TryGetComponent<WGCathedralLayerComponent>(args.MapUid, out var layer))
            args.WorldHandle.DrawRect(WGSteepleSightSystem.Inside(layer), Color.Black);
    }
}
