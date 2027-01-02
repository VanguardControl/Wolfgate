using Content.Client._Crescent.SpaceBiomes;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._Crescent.SpaceBiomes;
using Content.Shared._WG.Planets;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Planets;

/// <summary>Writes a planet's name across the screen as somebody comes to it. Without this each of its layers is announced as Uncharted Space.</summary>
public sealed partial class WGPlanetNameSystem : EntitySystem
{
    /// <summary>What every map is announced as that isn't a place of its own.</summary>
    private static readonly ProtoId<SpaceBiomePrototype> Nowhere = "BiomeDefault";

    /// <summary>How long a name takes to be written, and how long after it began it isn't cut short by another layer of its planet.</summary>
    private static readonly TimeSpan Writes = TimeSpan.FromSeconds(2), Stands = TimeSpan.FromSeconds(4);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;

    /// <summary>The planet somebody is on, and when it was named.</summary>
    private NetEntity? _planet;
    private TimeSpan _named;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBiomeSwapMessage>(OnPlace, after: new[] { typeof(SpaceTextDisplaySystem) });
    }

    private void OnPlace(ref SpaceBiomeSwapMessage args)
    {
        var map = CompOrNull<TransformComponent>(_player.LocalEntity)?.MapUid;
        // Between two of its layers a ship is on a map of its own.
        if (TryComp<CEZTransitMapComponent>(map, out var transit))
            map = transit.LowerMap ?? transit.UpperMap;

        if (!TryComp<WGPlanetLayerComponent>(map, out var layer))
        {
            _planet = null;
            return;
        }

        if (args.Id != Nowhere || !TryComp<WGPlanetEnvironmentComponent>(map, out var world) || world.PlanetName is not { Length: > 0 } name
            || !_overlays.TryGetOverlay<SpaceBiomeTextOverlay>(out var banner))
            return;

        var now = _timing.CurTime;
        var here = layer.Network != null && layer.Network == _planet;
        banner.Reset();
        banner.ResetDescription();
        if (here && now > _named + Stands)
            return;

        banner.Text = name;
        banner.CharInterval = Writes / name.Length;
        if (here)
            banner.Index = name.Length - 1;
        else
            (_planet, _named) = (layer.Network, now);
    }
}
