using System.Numerics;
using Content.Client._WG.Cathedral.Procession;
using Content.Client._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Steeple;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Steeple;

/// <summary>What is outside the steeple: the headstones that go by, and as it is sung the sea, and a harbour for whoever sits in the ninth seat.</summary>
public sealed partial class WGSteepleSightSystem : EntitySystem
{
    /// <summary>The middle of its decks from the middle of the church, and tiles from there to the outside of their walls.</summary>
    public static readonly Vector2 Middle = new(0f, 11f);
    public const float Walls = 8.5f;

    /// <summary>How much of the sung world somebody sees when the sea begins to show, and when all of it does.</summary>
    private const float From = 0.5f, Whole = 0.6f;

    /// <summary>Seconds the harbour takes to come up, and to go once they are on their feet.</summary>
    private const float Comes = 4f, Goes = 0.6f;

    /// <summary>Loudest the sea is, in the engine's decibels, and how long what is heard of it goes on.</summary>
    private const float Loudest = 0f, Length = 36f;

    private const string Surf = "/Audio/_WG/Cathedral/Shard/sea.ogg";

    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private WGCathedralHymnSystem _hymn = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;

    private EntityUid? _surf;

    /// <summary>How much there is of the sea outside the windows, 0 to 1. None unless you are at one.</summary>
    public float Outside { get; private set; }

    /// <summary>How much there is of the harbour, 0 to 1.</summary>
    public float Harbour { get; private set; }

    /// <summary>What was last to be read along its quay, and how long you have sat there. They stay while it goes.</summary>
    public IReadOnlyList<string> Ships { get; private set; } = Array.Empty<string>();
    public string Yours { get; private set; } = string.Empty;
    public TimeSpan Sat { get; private set; }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(WGCathedralSightSystem));
        _overlays.AddOverlay(new WGSteepleShaftOverlay());
        _overlays.AddOverlay(new WGLighthouseSeaOverlay());
        _overlays.AddOverlay(new WGPassingStonesOverlay());
        _overlays.AddOverlay(new WGHarbourOverlay());
        _overlays.AddOverlay(new WGHarbourNamesOverlay(this));
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<WGSteepleShaftOverlay>();
        _overlays.RemoveOverlay<WGLighthouseSeaOverlay>();
        _overlays.RemoveOverlay<WGPassingStonesOverlay>();
        _overlays.RemoveOverlay<WGHarbourOverlay>();
        _overlays.RemoveOverlay<WGHarbourNamesOverlay>();
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var layer = _maps.TryGetMap(_eyes.CurrentEye.Position.MapId, out var map) ? CompOrNull<WGCathedralLayerComponent>(map) : null;
        Outside = layer != null && IsInside(layer) ? Math.Clamp((_sight.Amount - From) / (Whole - From), 0f, 1f) : 0f;

        // There is nothing to be seen of it where the song isn't heard.
        var goal = 0f;
        if (CompOrNull<WGHarbourSightComponent>(_player.LocalEntity) is { } sight)
        {
            goal = 1f - _hymn.Amount;
            (Ships, Yours, Sat) = (sight.Ships, sight.Yours, _timing.CurTime - sight.Since);
        }

        Harbour += Math.Clamp(goal - Harbour, -frameTime / Goes, frameTime / Comes);
        // Nobody who is somewhere else reads the sound of it.
        if (layer != null || _surf != null)
            _sight.Loop(ref _surf, Surf, Length, Loudest, Math.Max(Outside, Harbour));
    }

    /// <summary>The tiles that are within its walls.</summary>
    public static Box2i Inside(WGCathedralLayerComponent layer)
    {
        var (middle, walls) = (layer.Centre + Middle, new Vector2(Walls));
        return new Box2i((middle - walls).Floored(), (middle + walls).Floored());
    }

    /// <summary>Whether you look out from one of the decks.</summary>
    private bool IsInside(WGCathedralLayerComponent layer)
    {
        if (_player.LocalEntity == null || layer.Ground || layer.Under)
            return false;

        var off = _eyes.CurrentEye.Position.Position - layer.Centre - Middle;
        return Math.Max(MathF.Abs(off.X), MathF.Abs(off.Y)) < Walls;
    }
}
