using System.Numerics;
using Content.Client._WG.Audio;
using Content.Client._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared.CCVar;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cathedral.Land;

/// <summary>The recorders on the crypts' shelves. What each says follows from its place and the clock, so only the gaps are networked.</summary>
public sealed partial class WGCryptVoicesSystem : EntitySystem
{
    /// <summary>Seconds between two looks at which shelves are near.</summary>
    private const float Every = 0.25f;

    /// <summary>The shelves within reach at which the murmur is at its loudest.</summary>
    private const int Crowd = 10;

    /// <summary>The murmur at its loudest in decibels, and the volume at which it isn't heard.</summary>
    private const float Loudest = -1f, Silent = -60f;

    private static readonly ResPath[] Takes =
    {
        new("/Audio/_WG/Cathedral/Shard/murmur_1.ogg"), new("/Audio/_WG/Cathedral/Shard/murmur_2.ogg"), new("/Audio/_WG/Cathedral/Shard/murmur_3.ogg"),
    };

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGAudioPreloadSystem _preload = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;

    private readonly HashSet<Entity<WGCryptShelfComponent>> _found = new();
    private readonly List<(Vector2i Tile, Vector2 At, float Distance)> _near = new();
    private readonly List<WGCryptVoice> _said = new();
    private readonly (EntityUid? Playing, long Round)[] _murmur = { (null, -1), (null, -1) };
    private TimeSpan _next;
    private float _volume = 1f, _gain, _hush = 1f;

    /// <summary>What is being said near the eye now, the nearest first.</summary>
    public IReadOnlyList<WGCryptVoice> Said => _said;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, CCVars.AmbienceVolume, value => _volume = value, true);
        _overlays.AddOverlay(new WGCryptVoicesOverlay(this, _eyes, _ui, _cache));
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<WGCryptVoicesOverlay>();
        Hush();
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _said.Clear();
        var eye = _eyes.CurrentEye.Position;
        if (!_maps.TryGetMap(eye.MapId, out var map) || !TryComp<WGCathedralLayerComponent>(map, out var layer) || !layer.Under)
        {
            _near.Clear();
            Hush();
            return;
        }

        var now = _timing.CurTime;
        if (now >= _next || now < _next - TimeSpan.FromSeconds(1))
        {
            _next = now + TimeSpan.FromSeconds(Every);
            Look(map.Value, eye);
        }

        // As it is sung the cellar is empty.
        var there = Math.Clamp(1f - _sight.Amount * 2f, 0f, 1f);
        var rung = layer.Keeps(WGCathedralChapelKind.Belfry);
        var held = layer.Held(now);
        var t = WGCathedralBreath.At(now);
        if (there > 0f && !held)
        {
            foreach (var (tile, at, _) in _near)
            {
                if (WGCryptVoices.Into(tile, t, rung) is { } into)
                    _said.Add(new WGCryptVoice(at, WGCryptVoices.Line(tile), (float) into, there));
                if (_said.Count >= WGCryptVoices.Most)
                    break;
            }
        }

        _hush = Math.Clamp(_hush + (held ? -frameTime / 0.08f : frameTime / 0.15f), 0f, 1f);
        _gain += Math.Clamp(Math.Min(1f, _near.Count / (float) Crowd) * there - _gain, -frameTime, frameTime);
        Murmur(now);
    }

    /// <summary>The shelves within reach that aren't beside a gap, the nearest first.</summary>
    private void Look(EntityUid map, MapCoordinates eye)
    {
        _near.Clear();
        _found.Clear();
        var gaps = CompOrNull<WGCryptGapsComponent>(map);
        _lookup.GetEntitiesInRange(eye.MapId, eye.Position, WGCryptVoices.Reach + 1f, _found);
        foreach (var shelf in _found)
        {
            var xform = Transform(shelf);
            var at = _transform.GetWorldPosition(xform);
            var distance = (at - eye.Position).Length();
            var tile = xform.LocalPosition.Floored();
            if (distance <= WGCryptVoices.Reach && gaps?.Quiet(tile) != true)
                _near.Add((tile, at, distance));
        }

        _near.Sort((a, b) => a.Distance.CompareTo(b.Distance));
    }

    /// <summary>The sound of a great many of them at once. Takes follow each other by the clock, each fading into the next.</summary>
    private void Murmur(TimeSpan now)
    {
        if (_gain <= 0.001f)
        {
            Hush();
            return;
        }

        var round = (long) Math.Floor(now.TotalSeconds / WGCryptVoices.Round);
        ref var playing = ref _murmur[round & 1];
        var take = Takes[round % Takes.Length];
        _preload.Request(take);
        if (playing.Round != round && _preload.IsReady(take))
        {
            _audio.Stop(playing.Playing);
            var into = (float) (now.TotalSeconds - round * WGCryptVoices.Round);
            var param = AudioParams.Default.WithVolume(Silent).WithPlayOffset(into);
            playing = (_audio.PlayGlobal(new SoundPathSpecifier(take), Filter.Local(), false, param)?.Entity, round);
        }

        var gain = _gain * _hush * _volume;
        foreach (var (entity, _) in _murmur)
        {
            if (entity is { } sound && !TerminatingOrDeleted(sound))
                _audio.SetVolume(sound, gain <= 0.001f ? Silent : Loudest + 20f * MathF.Log10(gain));
        }
    }

    private void Hush()
    {
        _gain = 0f;
        for (var i = 0; i < _murmur.Length; i++)
        {
            if (_murmur[i].Round < 0)
                continue;

            _audio.Stop(_murmur[i].Playing);
            _murmur[i] = (null, -1);
        }
    }
}

/// <summary>One shelf that is saying something: where, which line, how many seconds into it, and how solid it is.</summary>
public readonly record struct WGCryptVoice(Vector2 At, int Line, float Into, float Alpha);
