using System.Numerics;
using Content.Client._WG.Noise;
using Content.Client._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics.Echo;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Echo;

/// <summary>
/// Echo on this client: Read's lights on the Look view, Dread on the screen and in the ears of whoever is under it, the light
/// of whoever a Vigil is kept over, and the Angler's eye in its psion's colour.
/// </summary>
public sealed partial class WGPsionicEchoSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGMasterGainSystem _gain = default!;
    [Dependency] private WGPsionicLookSystem _look = default!;

    private const string DreadKey = "psionics-dread";

    /// <summary>How much of the mix is left under Dread: the heartbeat, and little else.</summary>
    private const float DreadGain = 0.5f;

    /// <summary>Minds older than this are not drawn.</summary>
    private static readonly TimeSpan Stale = TimeSpan.FromSeconds(1.5);

    private static readonly Color Calm = Color.FromHex("#8fd8c0");
    private static readonly Color Afraid = Color.FromHex("#f2d36b");
    private static readonly Color Hurt = Color.FromHex("#f08a3c");
    private static readonly Color Dying = Color.FromHex("#ff4d5e");

    private readonly List<WGPsionicMindLight> _minds = new();
    private TimeSpan _heard;
    private WGPsionicDreadOverlay _dread = default!;
    private WGPsionicVigilOverlay _vigil = default!;
    private WGPsionicReadOverlay _read = default!;

    /// <summary>The minds Read finds now, or none once the server has stopped saying.</summary>
    internal IReadOnlyList<WGPsionicMindLight> Minds
    {
        get
        {
            if (_timing.RealTime - _heard > Stale)
                _minds.Clear();
            return _minds;
        }
    }

    /// <summary>The colour of a mind's light.</summary>
    internal static Color Light(WGPsionicMindState state) => state switch
    {
        WGPsionicMindState.Afraid => Afraid,
        WGPsionicMindState.Hurt => Hurt,
        WGPsionicMindState.Dying => Dying,
        _ => Calm,
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGPsionicReadSightEvent>(OnRead);
        SubscribeLocalEvent<WGPsionicAnglerComponent, ComponentStartup>(OnAnglerStartup);
        SubscribeLocalEvent<WGPsionicAnglerComponent, AfterAutoHandleStateEvent>(OnAnglerState);
        _look.DrawExtra += DrawMinds;
        _dread = new WGPsionicDreadOverlay();
        _vigil = new WGPsionicVigilOverlay();
        _overlays.AddOverlay(_vigil);
        _read = new WGPsionicReadOverlay(this);
        _overlays.AddOverlay(_read);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _look.DrawExtra -= DrawMinds;
        _overlays.RemoveOverlay(_dread);
        _overlays.RemoveOverlay(_vigil);
        _overlays.RemoveOverlay(_read);
        _gain.Clear(DreadKey);
    }

    private void OnRead(WGPsionicReadSightEvent ev)
    {
        _minds.Clear();
        _minds.AddRange(ev.Minds);
        _heard = _timing.RealTime;
    }

    private void DrawMinds(DrawingHandleWorld handle, Box2Rotated bounds, MapId map)
    {
        var time = (float) _timing.RealTime.TotalSeconds;
        foreach (var mind in Minds)
        {
            if (GetEntity(mind.Map) is not { Valid: true } mapUid
                || !TryComp(mapUid, out TransformComponent? mapXform)
                || mapXform.MapID != map)
                continue;

            // The one they are reading has a light of its own, whether they look or not.
            if (mind.Marked)
                continue;

            var colour = Light(mind.State);

            // A dying light flickers; the rest breathe.
            var pulse = mind.State == WGPsionicMindState.Dying
                ? 0.5f + 0.5f * MathF.Abs(MathF.Sin(time * 7f))
                : 0.8f + 0.2f * MathF.Sin(time * 2f + mind.Position.X);
            handle.DrawCircle(mind.Position, 0.45f, colour.WithAlpha(0.18f * pulse));
            handle.DrawCircle(mind.Position, 0.18f, colour.WithAlpha(0.85f * pulse));
        }
    }

    private void OnAnglerStartup(Entity<WGPsionicAnglerComponent> ent, ref ComponentStartup args)
    {
        SetEye(ent);
    }

    private void OnAnglerState(Entity<WGPsionicAnglerComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        SetEye(ent);
    }

    private void SetEye(Entity<WGPsionicAnglerComponent> ent)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite) && _sprite.LayerMapTryGet((ent, sprite), WGPsionicAnglerLayers.Eye, out _, false))
            _sprite.LayerSetColor((ent, sprite), WGPsionicAnglerLayers.Eye, ent.Comp.Colour);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var under = _player.LocalEntity is { } local
                    && TryComp<WGPsionicDreadComponent>(local, out var dread)
                    && _timing.CurTime < dread.Until;
        _gain.Set(DreadKey, under ? DreadGain : 1f);
        if (under && !_overlays.HasOverlay<WGPsionicDreadOverlay>())
            _overlays.AddOverlay(_dread);
        else if (!under && _overlays.HasOverlay<WGPsionicDreadOverlay>())
            _overlays.RemoveOverlay(_dread);
    }
}
