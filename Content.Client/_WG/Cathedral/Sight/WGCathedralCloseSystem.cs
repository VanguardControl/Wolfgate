using System.Numerics;
using Content.Shared._WG.Cathedral.Land;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Sight;

/// <summary>Finds out from the server who it is in the close that the cursor is on.</summary>
public sealed partial class WGCathedralCloseSystem : EntitySystem
{
    /// <summary>How long it is between two questions.</summary>
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(0.5);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    /// <summary>What there is to say of everybody who was asked after, by their tile from the middle of the church.</summary>
    private readonly Dictionary<Vector2i, string> _names = new();
    private WGCathedralCloseOverlay _close = default!;
    private (int Standing, int Empty) _of;
    private TimeSpan _next;

    /// <summary>What to write over whoever the cursor is on, and where. Null for nobody, and until the server has answered.</summary>
    public (Vector2 At, string Text)? Label { get; private set; }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGStandingNameEvent>(OnName);
        _overlays.AddOverlay(_close = new WGCathedralCloseOverlay());
        _overlays.AddOverlay(new WGCathedralCloseLabelOverlay(this));
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<WGCathedralCloseOverlay>();
        _overlays.RemoveOverlay<WGCathedralCloseLabelOverlay>();
    }

    private void OnName(WGStandingNameEvent ev)
    {
        _names[ev.Tile] = Loc.GetString($"wg-cathedral-close-{ev.Who.ToString().ToLowerInvariant()}", ("name", ev.Name));
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        Label = null;
        var mouse = _input.MouseScreenPosition;
        if (!_close.Anybody || !mouse.IsValid || _ui.MouseGetControl(mouse) is not IViewportControl viewport
            || _close.Under(viewport.PixelToMap(mouse.Position)) is not { } who || !TryComp<WGCathedralLayerComponent>(_close.Map, out var layer))
            return;

        // As they go in or others come, somebody else may have the place.
        if (_of != (layer.Standing, layer.Empty.Count))
        {
            _of = (layer.Standing, layer.Empty.Count);
            _names.Clear();
        }

        if (_names.TryGetValue(who.Tile, out var text))
        {
            Label = (who.Head, text);
            return;
        }

        if (_timing.RealTime < _next)
            return;

        _next = _timing.RealTime + Every;
        RaiseNetworkEvent(new WGStandingAskEvent(who.Tile));
    }
}
