using Content.Shared._WG.Psionics.Heat;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Heat;

/// <summary>Remembers the heat that crosses the view, for <see cref="WGPsionicHeatOverlay"/> to draw.</summary>
public sealed partial class WGPsionicHeatVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    /// <summary>How long heat takes to cross, in seconds.</summary>
    public const float Crossing = 0.7f;

    /// <summary>Heat on its way from one place to another.</summary>
    public readonly record struct Stream(EntityCoordinates From, EntityCoordinates To, float Share, TimeSpan Start);

    public readonly List<Stream> Streams = new();
    private WGPsionicHeatOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGPsionicHeatFlowEvent>(OnFlow);
        _overlay = new WGPsionicHeatOverlay();
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        Streams.RemoveAll(s => (_timing.RealTime - s.Start).TotalSeconds > Crossing);
    }

    /// <summary>How strong a look this much heat has, up to what the deepest Esper can take.</summary>
    public static float ShareOf(int joules)
    {
        return Math.Clamp(joules / 60_000f, 0.15f, 1f);
    }

    private void OnFlow(WGPsionicHeatFlowEvent ev)
    {
        Streams.Add(new Stream(GetCoordinates(ev.From), GetCoordinates(ev.To), ShareOf(ev.Joules), _timing.RealTime));
    }
}
