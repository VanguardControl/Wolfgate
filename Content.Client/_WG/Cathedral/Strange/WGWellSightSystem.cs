using Content.Client._WG.Cathedral.Procession;
using Content.Shared._WG.Cathedral.Strange;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Containers;

namespace Content.Client._WG.Cathedral.Strange;

/// <summary>Whoever is down a well sees up it, as it is sung and whatever their eyes are doing: a round of gold sky, and somebody with a hand out.</summary>
public sealed partial class WGWellSightSystem : EntitySystem
{
    /// <summary>Seconds that it takes to come up and to go, and for a lid to be put on.</summary>
    private const float Comes = 0.8f, Goes = 0.25f;

    [Dependency] private AppearanceSystem _looks = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private WGCathedralHymnSystem _hymn = default!;

    /// <summary>How much of what is up there is seen, 0 to 1, and how much of it a lid lets by.</summary>
    public float Amount { get; private set; }
    public float Open { get; private set; } = 1f;

    /// <summary>Whether you are down one where the song is heard.</summary>
    public bool Down { get; private set; }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new WGWellOverlay());
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<WGWellOverlay>();
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        Down = _player.LocalEntity is { } me && _containers.TryGetContainingContainer((me, null, null), out var shaft) && shaft.ID == WGWell.Shaft
               && _hymn.Amount < 0.5f && Lid(shaft.Owner, frameTime);
        Amount = Math.Clamp(Amount + (Down ? frameTime / Comes : -frameTime / Goes), 0f, 1f);
    }

    /// <summary>Follows the lid of the well you are down.</summary>
    private bool Lid(EntityUid well, float frameTime)
    {
        var shut = _looks.TryGetData<bool>(well, WGWellVisuals.Lid, out var lid) && lid;
        Open = Math.Clamp(Open + (shut ? -frameTime : frameTime) / Goes, 0f, 1f);
        return true;
    }
}
