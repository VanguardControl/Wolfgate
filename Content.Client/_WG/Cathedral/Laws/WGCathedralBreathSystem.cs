using System.Numerics;
using Content.Client._WG.Audio;
using Content.Client._WG.Cathedral.Feasts;
using Content.Client._WG.Cathedral.Procession;
using Content.Client._WG.Cathedral.Sight;
using Content.Client._WG.WolfWeather;
using Content.Client.Audio;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.CCVar;
using Content.Shared.Light.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cathedral.Laws;

/// <summary>The breath as seen and heard: wind, ash, light from below, shadows, the hand and the bell. All of it follows from the clock.</summary>
public sealed partial class WGCathedralBreathSystem : EntitySystem
{
    /// <summary>Tiles a second the ash blows at the wind's strongest, so that it goes out as far as <see cref="WGCathedralBreath.Drift"/>.</summary>
    private const float Blow = 3f;

    /// <summary>The length of a shadow in tiles with the world open, and shut.</summary>
    private const float ShadowOpen = 1.4f, ShadowShut = 3f;

    private const float ShadowAlpha = 0.5f;

    /// <summary>What the ash is as it is sung, on an ordinary evening: chaff, from a harvest.</summary>
    private static readonly Color Chaff = Color.FromHex("#e2cf96");

    /// <summary>Seconds for which the ash in the air drops as a chapel loses a part, and how fast at first.</summary>
    private const float Falls = 1.2f, Drops = 14f;

    /// <summary>Tiles from the church within which there is no telling which way it lies.</summary>
    private const float Near = 12f;

    /// <summary>Seconds until the wind is the marsh's own for whoever has come into it.</summary>
    private const float Turns = 2f;

    /// <summary>Strokes of the bell after which it is softer for whoever has heard them, and by how many decibels.</summary>
    private const int Often = 10;
    private const float Softer = 3f;

    /// <summary>The sounds of one breath: when each starts, and how loud it is on the ground, above it, in the crypts and from its sky.</summary>
    public static readonly (double At, double Length, string Path, float Ground, float Above, float Under, float Afar)[] Sounds =
    {
        (1, 26, "/Audio/_WG/Cathedral/Shard/wind_out.ogg", -5f, -7f, -16f, -5f),
        (46, 21, "/Audio/_WG/Cathedral/Shard/wind_in.ogg", -5f, -7f, -16f, -5f),
        (WGCathedralBreath.Stroke, 11, "/Audio/_WG/Cathedral/Shard/stroke.ogg", -3f, -5f, -7f, -4f),
    };

    [Dependency] private AmbientSoundSystem _ambient = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private PointLightSystem _lights = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private WGAudioPreloadSystem _preload = default!;
    [Dependency] private WGCathedralAshSystem _ash = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralHymnSystem _hymn = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WGCathedralSongSystem _song = default!;
    [Dependency] private WGShardLightSystem _shardLights = default!;
    [Dependency] private WolfWeatherSystem _weather = default!;

    private readonly EntityUid?[] _playing = new EntityUid?[Sounds.Length];
    private readonly long[] _played = new long[Sounds.Length];

    /// <summary>When the bell was last rung by hand, once that has been heard.</summary>
    private TimeSpan? _rung;

    /// <summary>How often this player has heard the bell.</summary>
    private int _strokes;

    /// <summary>The last of the nave's own strokes that this player has heard the bell for.</summary>
    private long _third;

    private EntityUid? _map;
    private float _volume = 1f;

    /// <summary>How far you are into the marsh, 0 to 1.</summary>
    private float _marsh;

    /// <summary>Tiles this player can see for the ash at the edge of the world.</summary>
    public float EdgeSight { get; private set; } = WGCathedralEdgeOverlay.Wide;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, CCVars.AmbienceVolume, value => _volume = value, true);
        _overlays.AddOverlay(new WGCathedralStoneOverlay());
        _overlays.AddOverlay(new WGCathedralHandOverlay());
        _overlays.AddOverlay(new WGCathedralEdgeOverlay());
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<WGCathedralStoneOverlay>();
        _overlays.RemoveOverlay<WGCathedralHandOverlay>();
        _overlays.RemoveOverlay<WGCathedralEdgeOverlay>();
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var eye = _eyes.CurrentEye.Position;
        if (!_maps.TryGetMap(eye.MapId, out var map) || !TryComp<WGCathedralLayerComponent>(map, out var layer))
        {
            Leave();
            return;
        }

        if (_map != map)
        {
            Leave();
            _map = map;
            EdgeSight = WGCathedralEdgeOverlay.Wide;
            _preload.Request(new ResPath(WGCathedralSounds.Knell));
            for (var i = 0; i < Sounds.Length; i++)
            {
                IsRead(i);
            }
        }

        var now = _timing.CurTime;
        var t = WGCathedralBreath.At(now);
        var out_ = eye.Position - layer.Centre;
        var distance = out_.Length();
        var way = distance < 0.01f ? Vector2.Zero : out_ / distance * Math.Min(1f, distance / Near);
        EdgeSight = WGCathedralEdgeOverlay.Sight(EdgeSight, layer.Radius - distance, frameTime);

        var still = _config.GetCVar(CCVars.ReducedMotion);
        // Two people at a bellows. Each pipe that is gone takes a little of it.
        var wind = layer.Keeps(WGCathedralChapelKind.OrganLoft) ? layer.Left(WGCathedralChapelKind.OrganLoft) : 0f;
        // At the loss of a part all that hangs in the air drops, down the screen.
        var fell = (float) (_timing.RealTime - _ash.Fell).TotalSeconds;
        var drop = fell < Falls ? (-_eyes.CurrentEye.Rotation).RotateVec(-Vector2.UnitY) * (Drops * (1f - fell / Falls)) : Vector2.Zero;
        var feast = _feasts.On;
        var blows = WGCathedralBreath.Wind(t);
        // On one evening the ash isn't called home.
        if (feast?.AshStays == true)
            blows = Math.Max(0f, blows);
        // Where the song isn't heard it comes straight down.
        var world = 1f - _hymn.Amount;
        _weather.SetHue(map.Value, feast?.AshSung ?? Chaff, _sight.Amount);
        var marsh = layer.Ground && CompOrNull<WGCathedralPlaceComponent>(_player.LocalEntity)?.Place == WGCathedralPlace.Marsh;
        _marsh = Math.Clamp(_marsh + (marsh ? frameTime : -frameTime) / Turns, 0f, 1f);
        _weather.SetBlow(map.Value, still ? Vector2.Zero : Vector2.Lerp(way * (Blow * wind * blows * world), Stray(now), _marsh) + drop * (1f - _hymn.Hers));

        var open = WGCathedralBreath.Open(t);
        if (layer.Ground && TryComp<SunShadowComponent>(map, out var shadow))
        {
            // As it is sung they point away from it, as if it were the sun.
            var side = 1f - 2f * _sight.Amount;
            shadow.Direction = -way * (ShadowShut + (ShadowOpen - ShadowShut) * open) * side;
            // In the marsh only a lamp throws any.
            shadow.Alpha = layer.Still ? 0f : ShadowAlpha * Math.Abs(side) * world * (1f - _marsh);
        }

        // While one hand does the work of two the nave has strokes of its own. They are heard and seen to come as the world's are.
        var quick = layer is { Quick: true, Ground: true } && WGCathedralNave.Contains(out_);
        Light(map.Value, layer, open, quick, now);
        Sound(layer, now, quick, feast?.Mute == true || _hymn.Hers > 0.5f);
    }

    /// <summary>The wind in the marsh, which goes any way it likes.</summary>
    private static Vector2 Stray(TimeSpan now)
    {
        var t = now.TotalSeconds;
        var way = new Angle(2.1 * Math.Sin(t / 11) + 1.7 * Math.Sin(t / 7.3 + 1) + t / 40);
        return way.ToVec() * (float) (Blow * (0.4 + 0.2 * Math.Sin(t / 5)));
    }

    /// <summary>Brings the light from below up and down, and turns the gap in every lamp's light to where the hand lies.</summary>
    private void Light(EntityUid map, WGCathedralLayerComponent layer, float open, bool quick, TimeSpan now)
    {
        if (!layer.Keeps(WGCathedralChapelKind.CharnelHouse))
            open = 0f;

        // Shut your eyes, and every lamp that was put out is lit.
        var dark = _feasts.Dark;
        open *= dark ? 0f : layer.Left(WGCathedralChapelKind.CharnelHouse);
        var below = EntityQueryEnumerator<WGBreathLightComponent, PointLightComponent>();
        while (below.MoveNext(out var uid, out var breath, out var light))
        {
            _lights.SetEnergy(uid, breath.Energy * open, light);
        }

        var lanterns = EntityQueryEnumerator<WGBeadleLanternComponent, PointLightComponent>();
        while (lanterns.MoveNext(out var uid, out var lantern, out var light))
        {
            _lights.SetEnergy(uid, dark ? 0f : lantern.Energy * WGVolley.Lantern(now), light);
        }

        if (layer.Bearings.Count == 0)
            return;

        // The gap is drawn to the east of its mask.
        var hand = new Angle(WGCathedralBreath.Hand(now, layer.Bearings, layer.Keeps(WGCathedralChapelKind.Belfry)));
        var sung = _sight.Amount >= 0.5f;
        // They dip before the bell, and are the only warning of it.
        var dip = layer.Keeps(WGCathedralChapelKind.Belfry) ? WGCathedralBreath.Lamps(WGCathedralBreath.At(now)) : 1f;
        if (layer.Rung is { } rung && (now - rung).TotalSeconds is var since and >= 0 and < WGCathedralBreath.Lasts + 1)
            dip = Math.Min(dip, WGCathedralBreath.Lamps((WGCathedralBreath.Stroke + since) % WGCathedralBreath.Length));
        if (quick)
            dip = Math.Min(dip, WGCathedralBreath.Lamps(WGCathedralNave.Into(now)));
        var lamps = EntityQueryEnumerator<WGHandLampComponent, PointLightComponent, TransformComponent>();
        while (lamps.MoveNext(out var uid, out var lamp, out var light, out var xform))
        {
            if (xform.MapUid != map)
                continue;

            var gone = !sung && (lamp.Out || !layer.Keeps(WGCathedralChapelKind.Slipway) && WGHandLampComponent.OnACell(xform.LocalPosition.Floored(), layer));
            _shardLights.SetRed((uid, light), dark || gone ? 0f : layer.Alarm ? 0.5f : null);
            _shardLights.SetDip((uid, light), dip);
            _ambient.SetAmbience(uid, !dark && !gone && dip >= 1f);
            if (lamp.Dark != (dark || gone))
            {
                lamp.Dark = !lamp.Dark;
                _sprites.LayerSetRsiState(uid, 0, lamp.Dark ? "out" : "lit");
            }

#pragma warning disable RA0002 // The light system has no method for a mask's turn.
            light.Rotation = hand - xform.LocalRotation;
#pragma warning restore RA0002
        }
    }

    /// <summary>Whether a sound of the breath can be played without a wait. The first time it is asked for, it is read.</summary>
    public bool IsRead(int index)
    {
        var file = new ResPath(Sounds[index].Path);
        _preload.Request(file);
        return _preload.IsReady(file);
    }

    /// <summary>In which breath a sound last began, and how many seconds ago. The bell goes on ringing into the next breath.</summary>
    public static (long Breath, double Into) Began(double at, TimeSpan now)
    {
        var into = WGCathedralBreath.At(now) - at;
        return into < 0 ? (WGCathedralBreath.Count(now) - 1, into + WGCathedralBreath.Length) : (WGCathedralBreath.Count(now), into);
    }

    /// <summary>Starts each sound of the breath at its time; for whoever comes in the middle of one, in the middle.</summary>
    private void Sound(WGCathedralLayerComponent layer, TimeSpan now, bool quick, bool mute)
    {
        for (var i = 0; i < Sounds.Length; i++)
        {
            var sound = Sounds[i];
            var (breath, into) = Began(sound.At, now);
            // On a ship in its orbit it is heard as it is from its sky.
            if (into >= sound.Length || _played[i] == breath + 1 || _song.Afar != null || !IsRead(i))
                continue;

            _played[i] = breath + 1;
            var by = sound.At >= WGCathedralBreath.Stroke ? WGCathedralChapelKind.Belfry : WGCathedralChapelKind.OrganLoft;
            // The bell is struck on every evening, and on one of them nothing is heard of it.
            if (layer.Keeps(by) && !(mute && by == WGCathedralChapelKind.Belfry))
                Play(layer, i, by, into);
        }

        var last = Sounds.Length - 1;
        var third = (long) Math.Floor(now.TotalSeconds / WGCathedralNave.Third);
        if (quick && third != _third && WGCathedralNave.Held(now))
        {
            _third = third;
            if (!mute && !WGCathedralBreath.Held(WGCathedralBreath.At(now)))
                Play(layer, last, WGCathedralChapelKind.Belfry, WGCathedralNave.Into(now) - WGCathedralBreath.Stroke);
        }

        // Somebody has rung by hand, which can be at any time.
        if (layer.Rung is not { } rung || rung == _rung || now < rung)
            return;

        _rung = rung;
        var ago = (now - rung).TotalSeconds;
        if (!mute && ago < Sounds[last].Length)
            Play(layer, last, WGCathedralChapelKind.Belfry, ago);
    }

    private void Play(WGCathedralLayerComponent layer, int index, WGCathedralChapelKind by, double into)
    {
        var sound = Sounds[index];
        var volume = layer.Ground ? sound.Ground : layer.Under ? sound.Under : sound.Above;
        // The bell hangs crooked and rings flat once a chain is gone, and the wind is weaker for every pipe.
        var left = layer.Left(by);
        var bell = by == WGCathedralChapelKind.Belfry;
        if (bell && ++_strokes > Often)
            volume -= Softer;
        volume += SharedAudioSystem.GainToVolume(Math.Max(0.001f, _volume / CCVars.AmbienceVolume.DefaultValue));
        var param = AudioParams.Default.WithVolume(volume - (bell ? 0f : 6f * (1f - left)))
            .WithPitchScale(bell ? 1f - 0.12f * (1f - left) : 1f)
            .WithPlayOffset((float) into);
        _playing[index] = _audio.PlayGlobal(new SoundPathSpecifier(sound.Path), Filter.Local(), false, param)?.Entity;
    }

    private void Leave()
    {
        if (_map == null)
            return;

        _map = null;
        _rung = null;
        _marsh = 0f;
        for (var i = 0; i < _playing.Length; i++)
        {
            if (_playing[i] is { } playing && TryComp<AudioComponent>(playing, out var audio))
                _audio.Stop(playing, audio);

            _playing[i] = null;
            _played[i] = 0;
        }
    }
}
