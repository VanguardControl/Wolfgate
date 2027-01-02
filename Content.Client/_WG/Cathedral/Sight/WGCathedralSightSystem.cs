using Content.Client._WG.Audio;
using Content.Client._WG.Cathedral.Feasts;
using Content.Client._WG.Cathedral.Laws;
using Content.Client._WG.Cathedral.Procession;
using Content.Client._WG.Cathedral.Strange;
using Content.Client._WG.WolfWeather;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Lattice;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cathedral.Sight;

/// <summary>How much of the sung Shard the local player sees, with its light and larks. <c>WGTwofoldSystem</c> swaps the entities.</summary>
public sealed partial class WGCathedralSightSystem : EntitySystem
{
    /// <summary>Seconds it takes to come up or go, by Drift and by shutting your eyes.</summary>
    private const float Slow = 4f, Quick = 0.15f;

    /// <summary>Loudest the larks are, those who stand in the close, and those who talk on the road, in the engine's decibels: each is two.</summary>
    private const float LarksLoudest = -1f, CrowdLoudest = -3.5f, TalkLoudest = -2.5f;

    /// <summary>Tiles beyond the last of those in the close from which they are still heard, and the length of what is heard of them.</summary>
    private const float CrowdFades = 14f, CrowdLength = 24f;

    /// <summary>The length of what is heard of the talk, how much of it is heard in the fields, and seconds it takes to come nearer or go.</summary>
    private const float TalkLength = 24f, TalkFar = 0.3f, TalkFades = 3f;

    private const string Larks = "/Audio/_WG/Cathedral/Shard/larks.ogg", Crowd = "/Audio/_WG/Cathedral/Shard/close.ogg", Talk = "/Audio/_WG/Cathedral/Shard/talk.ogg";

    /// <summary>The sky's light as it is sung.</summary>
    private static readonly Color Gold = Color.FromHex("#c8a070");

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private WGAudioPreloadSystem _preload = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralHymnSystem _hymn = default!;
    [Dependency] private WGWellSightSystem _wells = default!;
    [Dependency] private WolfWeatherSystem _weather = default!;

    private EntityUid? _map;
    private EntityUid? _larks, _crowd, _talk;

    /// <summary>How near the talk on the road is, 0 to 1.</summary>
    private float _near;
    private float _volume = 1f;
    private WGCathedralSungOverlay? _sung;

    /// <summary>How much of it is seen now, 0 to 1, as it comes up and goes.</summary>
    public float Amount { get; private set; }

    /// <summary>How far your own eyes are shut, 0 to 1. The Choir's don't count, who see everyone.</summary>
    public float Shut { get; private set; }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, CCVars.AmbienceVolume, value => _volume = value, true);
        _overlays.AddOverlay(_sung = new WGCathedralSungOverlay());
        _overlays.AddOverlay(new WGLanternRibbonOverlay());
        _overlays.AddOverlay(new WGShutEyesOverlay());
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        if (_sung != null)
        {
            _overlays.RemoveOverlay(_sung);
            _sung.Dispose();
        }

        _overlays.RemoveOverlay<WGLanternRibbonOverlay>();
        _overlays.RemoveOverlay<WGShutEyesOverlay>();
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (!_maps.TryGetMap(_eyes.CurrentEye.Position.MapId, out var map) || !TryComp<WGCathedralLayerComponent>(map, out var layer))
        {
            Leave();
            return;
        }

        if (_map != map)
        {
            Leave();
            _map = map;
        }

        var me = _player.LocalEntity;
        var eyes = CompOrNull<WGShutEyesComponent>(me);
        var drift = TryComp<WGDriftComponent>(me, out var mind) ? mind.MindLevel * WGDriftComponent.LevelStep : 0f;
        var shut = eyes?.Shut == true;
        var goal = WGCathedralSight.Of(drift, shut, !layer.Still);
        // While they sing the close, the nave is as it is sung, and nobody has to shut their eyes for it.
        if (layer.Ground && layer.Closes(_timing.CurTime) && WGCathedralNave.Contains(_eyes.CurrentEye.Position.Position - layer.Centre))
            goal = 1f;
        // So it is down a well.
        if (_wells.Down)
            goal = 1f;
        // There is nothing to be seen of it where the song isn't heard, by anybody.
        goal *= 1f - _hymn.Amount;
        // Drift is told in steps, and nothing may be seen to jump.
        var step = frameTime / (Math.Abs(goal - Amount) > 0.2f || shut ? Quick : Slow);
        Amount += Math.Clamp(goal - Amount, -step, step);
        Shut += Math.Clamp((shut && !eyes!.Theirs ? 1f : 0f) - Shut, -frameTime / Quick, frameTime / Quick);

        // With the lamps out the sky is dark as well, and only as it is seen.
        if (layer.Ground && _feasts.On?.Sky is { } sky)
            _weather.SetTint(map.Value, Color.InterpolateBetween(sky, Gold, Amount), 1f);
        else
            _weather.SetTint(map.Value, Gold, layer.Ground ? Amount : 0f);
        Sing(layer, frameTime);
    }

    /// <summary>The larks, the same four, once a breath, people talking on the road, and a great many being quiet. Only as it is sung.</summary>
    private void Sing(WGCathedralLayerComponent layer, float frameTime)
    {
        Loop(ref _larks, Larks, (float) WGCathedralBreath.Length, LarksLoudest, layer.Under ? 0f : Amount);

        var crowd = 0f;
        var at = _eyes.CurrentEye.Position.Position - layer.Centre;
        // On the stroke not even that.
        if (layer is { Ground: true, Standing: > 0 } && !layer.Held(_timing.CurTime) && !WGCathedralNave.Contains(at))
            crowd = Amount * Math.Clamp((WGStanding.Reach + CrowdFades - at.Length()) / CrowdFades, 0f, 1f);
        Loop(ref _crowd, Crowd, CrowdLength, CrowdLoudest, crowd);

        var near = !layer.Ground || layer.Held(_timing.CurTime) || _feasts.On?.Mute == true ? 0f
            : CompOrNull<WGCathedralPlaceComponent>(_player.LocalEntity)?.Place switch
            {
                WGCathedralPlace.Road or WGCathedralPlace.Village => 1f,
                WGCathedralPlace.Fields or WGCathedralPlace.Yard or null => TalkFar,
                _ => 0f,
            };
        _near += Math.Clamp(near - _near, -frameTime / (near == 0f ? Quick : TalkFades), frameTime / TalkFades);
        Loop(ref _talk, Talk, TalkLength, TalkLoudest, Amount * _near);
    }

    /// <summary>Keeps something that goes on all the while as loud as it should be, in step with the world's clock.</summary>
    public void Loop(ref EntityUid? playing, string path, float length, float loudest, float gain)
    {
        // Read beforehand and off the main thread: it is over a minute long.
        var file = new ResPath(path);
        _preload.Request(file);
        if (gain <= 0.01f || _volume <= 0f || !_preload.IsReady(file))
        {
            playing = _audio.Stop(playing);
            return;
        }

        if (playing == null || TerminatingOrDeleted(playing))
        {
            var into = (float) (_timing.CurTime.TotalSeconds % length);
            playing = _audio.PlayGlobal(new SoundPathSpecifier(path), Filter.Local(), false,
                AudioParams.Default.WithLoop(true).WithVolume(-60f).WithPlayOffset(into))?.Entity;
        }

        _audio.SetVolume(playing, loudest + SharedAudioSystem.GainToVolume(gain * _volume / CCVars.AmbienceVolume.DefaultValue));
    }

    private void Leave()
    {
        if (_map == null)
            return;

        if (!TerminatingOrDeleted(_map.Value))
            _weather.SetTint(_map.Value, Gold, 0f);
        _map = null;
        Amount = Shut = _near = 0f;
        _larks = _audio.Stop(_larks);
        _crowd = _audio.Stop(_crowd);
        _talk = _audio.Stop(_talk);
    }
}
