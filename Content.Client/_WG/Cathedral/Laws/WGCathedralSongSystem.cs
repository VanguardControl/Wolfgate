using System.Numerics;
using Content.Client._WG.Cathedral.Feasts;
using Content.Client._WG.Cathedral.Procession;
using Content.Client._WG.Cathedral.Steeple;
using Content.Client._WG.CodaSong;
using Content.Client.Audio;
using Content.Client._WG.Audio;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Music;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.CodaSong;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.CCVar;
using Robust.Client.Audio;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cathedral.Laws;

/// <summary>Plays the Shard's song: the current setting at the current bar, mixed for where the player stands, without the player's own part.</summary>
public sealed partial class WGCathedralSongSystem : EntitySystem
{
    /// <summary>How much of a stem is heard at its loudest with the slider at one, and the volume at which it isn't heard.</summary>
    private const float Loudest = 0.53f, Silent = -60f;

    /// <summary>How much of the alarm is heard from its sky, and how near the world has to be for the Coda's own song to give way to this one.</summary>
    private const float AlarmAfar = 0.6f, Takes = 0.2f;

    /// <summary>Seconds a voice takes to come up or fall away as the listener goes from place to place.</summary>
    private const float Cross = 2.5f;

    /// <summary>Tiles within which those who walk are the ones that are heard humming, and how much is gone from it once all of them have stopped.</summary>
    private const float Hums = 12f, Hushed = 0.85f;

    /// <summary>Seconds before a setting begins at which its stems are read, off the main thread and one after the other.</summary>
    private const float ReadAhead = 25f;

    /// <summary>Seconds before the end of a setting from which nothing is brought in any more.</summary>
    private const float TooLate = 1f;

    private static readonly string[] Settings = { "first", "second", "third" };
    private static readonly string[] Names = { "soprano", "alto", "tenor", "bass", "profondo", "organ", "road", "wrath", "far" };

    [Dependency] private ContentAudioSystem _music = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGAudioPreloadSystem _preload = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralHymnSystem _hymn = default!;
    [Dependency] private WGCodaSongSystem _coda = default!;

    private readonly EntityUid?[] _stems = new EntityUid?[WGCathedralSong.Stems];

    /// <summary>What played each stem last. Its memory can't be freed before that has gone.</summary>
    private readonly EntityUid?[] _stopped = new EntityUid?[WGCathedralSong.Stems];
    private readonly float[] _gains = new float[WGCathedralSong.Stems];
    private readonly float[] _asked = new float[WGCathedralSong.Stems];

    /// <summary>The stems of each setting that are read, or being read. Three settings whole are some 250 MB, so they are given back.</summary>
    private readonly WGAudioLoad?[,] _loads = new WGAudioLoad?[Settings.Length, WGCathedralSong.Stems];
    private int _setting = -1;
    private long _turn = -1;
    private float _volume = 1f;
    private float _hush = 1f;

    /// <summary>Whether the player is where any of it is heard, and whether the alarm has been rung there.</summary>
    private bool _here, _alarm;

    /// <summary>Seconds since the alarm was rung.</summary>
    private float _rung;
    private TimeSpan _last;

    /// <summary>What is heard of the world from its sky, or from a ship in its orbit. Null on the world itself, and wherever it isn't to be seen.</summary>
    public WGShardAfar? Afar { get; private set; }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, CCVars.AmbientMusicVolume, value => _volume = value, true);
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        Stop();
        GiveBack();
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        Afar = null;
        // In a vehicle it is heard as it is outside.
        if (_player.LocalEntity is not { } me || !TryComp(CompOrNull<VehicleInteriorOccupantComponent>(me)?.Vehicle ?? me, out TransformComponent? xform))
        {
            Leave();
            return;
        }

        var now = _timing.CurTime;
        var layer = CompOrNull<WGCathedralLayerComponent>(xform.MapUid);
        Afar = Hear(me, xform, layer, now);
        // From so far off that none of it is left, it isn't read either.
        if (layer == null && (Afar is not { } sky || sky.Near <= 0f && Array.TrueForAll(_gains, gain => gain <= 0.001f)))
        {
            Leave();
            return;
        }

        _here = true;
        _alarm = Afar?.Alarm ?? layer!.Alarm;
        // On the world there is one song, and everybody hears the same of it. In its sky the Coda's own gives way from where this one is clear.
        _coda.Yields = Afar is not { } heard || heard.Near > (_coda.Yields ? Takes / 2f : Takes);
        _coda.Commands = _alarm && Afar == null;
        // Every sound was stopped with it.
        if (WGCathedralSong.Jumped(now, _last, frameTime))
            Stop();
        _last = now;
        if (_volume <= 0f)
        {
            Stop();
            GiveBack();
            return;
        }

        var (setting, into) = WGCathedralSong.At(now);
        var turn = (long) Math.Floor(now.TotalSeconds / WGCathedralSong.Length);
        // At its end a late state would have it start over twice.
        if (turn > _turn)
        {
            Stop();
            _turn = turn;
            _setting = setting;
            GiveBack(setting);
        }

        Start(into);
        if (into > WGCathedralSong.Length - ReadAhead)
            Read((setting + 1) % Settings.Length);

        var hushed = Afar is { } round ? AskAfar(round, now) : Ask(me, layer!, (_transform.GetWorldPosition(xform) - layer!.Centre).Length(), now);
        Mix(hushed, frameTime);
    }

    /// <summary>What somebody hears of the world who is round it and not on it.</summary>
    private WGShardAfar? Hear(EntityUid me, TransformComponent xform, WGCathedralLayerComponent? layer, TimeSpan now)
    {
        if (layer != null)
        {
            if (!IsAboard(layer, xform))
                return null;

            var mute = _feasts.On?.Mute == true;
            return new WGShardAfar(1f, true, !mute && !layer.Still && layer.Silent != WGChoirSides.Both,
                !mute && layer.Keeps(WGCathedralChapelKind.Belfry), layer.Alarm);
        }

        if (!TryComp<WGCathedralOrbitComponent>(xform.MapUid, out var sky))
            return null;

        var pose = WGCathedralOrbit.Pose(now, sky.Rose, sky.Goes);
        // It gives way to whatever sings near by, as a rift does.
        var near = CompOrNull<WGSongListenerComponent>(me)?.Source != null ? 0f
            : WGCathedralSong.Near((_transform.GetWorldPosition(xform) - sky.At).Length(), sky.Lamps / 60f, sky.Home) * pose.Laid;
        return new WGShardAfar(near, pose.Still < 1f, sky.Sings, sky.Rings, sky.Alarm);
    }

    /// <summary>Whether somebody is in its orbit and not at the top of the steeple, where nothing is heard but their own breath.</summary>
    private bool IsAboard(WGCathedralLayerComponent layer, TransformComponent xform)
    {
        if (!HasComp<WGOrbitLayerComponent>(xform.MapUid))
            return false;

        // The steeple's top is a grid like any other there, and the only one that is over the middle of its decks.
        return xform.GridUid is not { } uid || !TryComp<MapGridComponent>(uid, out var grid)
            || !grid.LocalAABB.Contains(Vector2.Transform(layer.Centre + WGSteepleSightSystem.Middle, _transform.GetInvWorldMatrix(uid)));
    }

    /// <summary>Gives the music and the memory back once the player is somewhere else.</summary>
    private void Leave()
    {
        if (!_here)
            return;

        _here = _alarm = false;
        _coda.Yields = false;
        Stop();
        GiveBack();
    }

    private static string Path(int setting, int stem) => $"/Audio/_WG/Cathedral/Office/{Settings[setting]}/{Names[stem]}.ogg";

    /// <summary>Whether a stem is wanted: the alarm only once it is rung, the whole of it only in its sky, and all others only on the world.</summary>
    private bool Wanted(int stem)
    {
        return (WGSongStem) stem switch
        {
            WGSongStem.Wrath => _alarm && Afar is not { Near: <= 0f },
            WGSongStem.Far => Afar is { Near: > 0f },
            _ => Afar == null,
        };
    }

    /// <summary>Brings in the stems that aren't sounding yet, each at the bar the others have come to.</summary>
    private void Start(double into)
    {
        Read(_setting);
        if (into > WGCathedralSong.Length - TooLate)
            return;

        for (var i = 0; i < _stems.Length; i++)
        {
            // One may have ended by itself, where the server's clock runs slow.
            if (_stems[i] is { } sounding && !Deleted(sounding) || !Wanted(i) || _loads[_setting, i]?.Audio is not { } stream)
                continue;

            _gains[i] = 0f;
            var param = AudioParams.Default.WithVolume(Silent).WithPlayOffset((float) into);
            // Without a file name, so that nothing reads it again by one.
            _stems[i] = _audio.PlayGlobal(stream, null, param)?.Entity;
        }
    }

    private void Read(int setting)
    {
        for (var i = 0; i < Names.Length; i++)
        {
            if (Wanted(i))
                _loads[setting, i] ??= _preload.Load(new ResPath(Path(setting, i)));
        }
    }

    /// <summary>Gives back the memory of every setting but one. Whatever played them has been stopped.</summary>
    private void GiveBack(int keep = -1)
    {
        for (var setting = 0; setting < Settings.Length; setting++)
        {
            for (var i = 0; i < Names.Length && setting != keep; i++)
            {
                if (_loads[setting, i] is { } load)
                    _preload.Release(load, _stopped[i]);
                _loads[setting, i] = null;
            }
        }
    }

    /// <summary>Asks for what is heard from the world's sky. Returns whether nothing is sung at the moment.</summary>
    private bool AskAfar(WGShardAfar heard, TimeSpan now)
    {
        Array.Clear(_asked);
        _asked[(int) WGSongStem.Far] = _alarm ? 0f : heard.Near * WGCathedralSong.Swell(now);
        _asked[(int) WGSongStem.Wrath] = _alarm ? heard.Near * AlarmAfar : 0f;
        return !heard.Sings || heard.Rings && WGCathedralBreath.Held(WGCathedralBreath.At(now));
    }

    /// <summary>Asks for what is heard at a place on the world, in tiles from the church. Returns whether nothing is sung at the moment.</summary>
    private bool Ask(EntityUid me, WGCathedralLayerComponent layer, float distance, TimeSpan now)
    {
        var gains = _asked;
        var place = CompOrNull<WGCathedralPlaceComponent>(me);
        var where = place?.Place ?? (layer.Under ? WGCathedralPlace.Crypts : layer.Ground ? WGCathedralPlace.Fields : WGCathedralPlace.Steeple);
        WGCathedralSong.Levels(gains, where, place?.Index ?? 1, distance, layer.Filled, layer.Silent, layer.Alarm);
        if (!layer.Alarm)
        {
            if (where == WGCathedralPlace.Road)
                gains[(int) WGSongStem.Road] *= 1f - Hushed * Quiet(me);
            Speakers(me, gains);
        }

        if (place?.Part is { } part)
        {
            // Whoever comes in with it hears it whole, for as long as it is theirs.
            var sings = CompOrNull<WGNaveVisitorComponent>(me)?.Hummed == WGCathedralBreath.Count(now) && WGCathedralBreath.Turn(now) == part;
            var heard = sings ? 1f : WGCathedralSong.Missing(Drift(me));
            gains[(int) part] *= heard;
            if (part == WGSongPart.Bass)
                gains[(int) WGSongStem.Profondo] *= 0.25f + 0.75f * heard;
        }

        return layer.Still || layer.Held(now) || _feasts.On?.Mute == true;
    }

    /// <summary>Brings every stem nearer to what is asked of it.</summary>
    private void Mix(bool hushed, float frameTime)
    {
        _rung = _alarm ? _rung + frameTime : 0f;
        if (_rung < WGCathedralSong.Bare)
            _asked[(int) WGSongStem.Wrath] = 0f;

        // Nothing is sung while the bell is held; the stems go on unheard, so that they are still together after it.
        _hush = Math.Clamp(_hush + (hushed ? -frameTime / 0.25f : frameTime / 0.6f), 0f, 1f);
        // It sits back under a fight's music, unless it is the alarm, and gives way to an internet sound or a mute.
        var held = _music.WgMusicHeldElsewhere ? 0f : _music.WgCombatMusicPlaying && !_alarm ? 0.35f : 1f;
        for (var i = 0; i < _stems.Length; i++)
        {
            if (_stems[i] is not { } stem || Deleted(stem))
                continue;

            var cross = _alarm ? WGCathedralSong.BreaksOff : Cross;
            _gains[i] += Math.Clamp(_asked[i] - _gains[i], -frameTime / cross, frameTime / cross);
            var gain = _gains[i] * _hush * (1f - _hymn.Amount) * held * _volume * Loudest;
            _audio.SetVolume(stem, gain <= 0.001f ? Silent : SharedAudioSystem.GainToVolume(gain));
        }
    }

    /// <summary>How many of those who walk near a listener have stopped humming because of somebody, 0 to 1.</summary>
    private float Quiet(EntityUid me)
    {
        var at = _transform.GetMapCoordinates(me);
        var (all, quiet) = (0, 0);
        var pilgrims = EntityQueryEnumerator<WGPilgrimComponent, TransformComponent>();
        while (pilgrims.MoveNext(out _, out var pilgrim, out var xform))
        {
            if (xform.MapID != at.MapId || (_transform.GetWorldPosition(xform) - at.Position).LengthSquared() > Hums * Hums)
                continue;

            all++;
            if (pilgrim.Quiet)
                quiet++;
        }

        return all == 0 ? 0f : (float) quiet / all;
    }

    /// <summary>A speaker that was brought here sings with everyone: the voice of the roads and the men under it, louder the nearer it is.</summary>
    private void Speakers(EntityUid me, float[] gains)
    {
        var at = _transform.GetMapCoordinates(me);
        var near = 0f;
        var speakers = EntityQueryEnumerator<WGAgreedSpeakerComponent, TransformComponent>();
        while (speakers.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapID == at.MapId)
                near = Math.Max(near, 1f - (_transform.GetWorldPosition(xform) - at.Position).Length() / WGAgreedSpeakerComponent.Range);
        }

        if (near <= 0f)
            return;

        gains[(int) WGSongStem.Road] = Math.Max(gains[(int) WGSongStem.Road], near);
        gains[(int) WGSongStem.Bass] = Math.Max(gains[(int) WGSongStem.Bass], near * 0.6f);
    }

    /// <summary>The Drift in a listener's head, in the steps the client is told it in.</summary>
    private float Drift(EntityUid me)
    {
        return TryComp<WGDriftComponent>(me, out var mind) ? mind.MindLevel * WGDriftComponent.LevelStep : 0f;
    }

    private void Stop()
    {
        for (var i = 0; i < _stems.Length; i++)
        {
            if (_stems[i] is { } stem)
                _stopped[i] = stem;
            _audio.Stop(_stems[i]);
            _stems[i] = null;
            _gains[i] = 0f;
        }

        _turn = -1;
    }
}
