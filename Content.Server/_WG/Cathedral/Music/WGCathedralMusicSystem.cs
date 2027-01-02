using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Hounds;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Procession;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Numob;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Server.Instruments;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Audio.Midi;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Music;

/// <summary>What music does on the Shard: people near stop to listen until it ends, and it plays again across the world a breath later.</summary>
public sealed partial class WGCathedralMusicSystem : EntitySystem
{
    /// <summary>Tiles from which people come, and through a wall.</summary>
    private const float Carries = 14f, ThroughWalls = 7f;

    /// <summary>Tiles from whoever plays at which they stand, how far apart, and at which they have come to their place.</summary>
    private const float Nearest = 3.5f, Furthest = 4.6f, Apart = 1.5f, There = 0.9f;

    /// <summary>What a tune that has no end is worth to those who listened, and Drift a second for whoever plays.</summary>
    private const float NoEnd = 35f, Drift = 0.1f;

    /// <summary>Most of them who listen to one tune, and most tunes that are played again at once.</summary>
    private const int MostListen = 14, MostEchoes = 4;

    /// <summary>Seconds before the bell at which a last note counts as on it.</summary>
    private const double Early = 1;

    private const string Issuer = "music";

    private static readonly TimeSpan Look = TimeSpan.FromSeconds(0.5);

    /// <summary>Without a note for this long it has ended; with a key held down, after the second.</summary>
    private static readonly TimeSpan Ends = TimeSpan.FromSeconds(1.5), EndsHeld = TimeSpan.FromSeconds(8);

    /// <summary>How long they listen before they have it, how long they stand there if there is no bell, and what they do is planned for.</summary>
    private static readonly TimeSpan Learns = TimeSpan.FromSeconds(WGCathedralBreath.Length * 2), NoBell = TimeSpan.FromSeconds(60), Stands = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan After = TimeSpan.FromSeconds(WGCathedralBreath.Length);
    private static readonly EntProtoId Echo = "WGCathedralEchoInstrument";
    private static readonly ProtoId<EmotePrototype> Hum = "WGHum";

    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InstrumentSystem _instruments = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private RotateToFaceSystem _face = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralCanonSystem _canon = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralHintSystem _hints = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralProcessionSystem _procession = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGDissenterSystem _dissenters = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;
    [Dependency] private WGSquadSystem _squads = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private TimeSpan _next;
    private double _t;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGNotesPlayedEvent>(OnPlayed);
        SubscribeLocalEvent<WGListeningComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGMusicianComponent, ComponentShutdown>((_, musician, _) => Close(musician));
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
    }

    /// <summary>Once it has been under they have forgotten every tune but the one.</summary>
    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Under && _world.TryGetGround(out var ground) && TryComp<WGCathedralMusicComponent>(ground, out var music))
            music.Knows.Clear();
    }

    private void OnPlayed(ref WGNotesPlayedEvent args)
    {
        if (!TryComp<WGCathedralVisitorComponent>(args.Player, out var visitor) || !_world.TryGetGround(out var ground)
            || Transform(args.Player).MapUid != ground.Value.Owner || !args.Notes.Any(Sounds))
        {
            // The end of a note counts too, for somebody who plays already.
            if (TryComp<WGMusicianComponent>(args.Player, out var going))
                Press(going, args.Notes);
            if (going?.Kept is { } keeps)
                keeps.Notes.Enqueue((_timing.CurTime + After, args.Notes));
            return;
        }

        // In the nave an instrument is a voice, and on the evening when nobody says anything a tune is a word.
        if (HasComp<WGNaveVisitorComponent>(args.Player))
        {
            if (!_news.ComesIn((args.Player, visitor)))
                _news.Aloud((args.Player, visitor), Carries);
            return;
        }

        if (_feasts.On?.Mute == true)
        {
            _news.Aloud((args.Player, visitor));
            return;
        }

        var now = _timing.CurTime;
        var musician = EnsureComp<WGMusicianComponent>(args.Player);
        if (!musician.Plays)
        {
            (musician.Plays, musician.Waits, musician.Instrument) = (true, null, args.Instrument);
            musician.Keys.Clear();
        }

        Press(musician, args.Notes);
        Keep(ground.Value, (args.Player, musician), args, now);
    }

    /// <summary>Whether a note was on the bell. Whoever waits for it is often a little early.</summary>
    private static bool OnTheBell(TimeSpan when) => WGCathedralBreath.At(when) >= WGCathedralBreath.Stroke - Early;

    private static bool Sounds(RobustMidiEvent note) => note.MidiCommand == RobustMidiCommand.NoteOn && note.Velocity > 0;

    private void Press(WGMusicianComponent musician, RobustMidiEvent[] notes)
    {
        foreach (var note in notes)
        {
            var key = note.Channel * 256 + note.Key;
            if (Sounds(note))
            {
                musician.Keys.Add(key);
                musician.Fell = _timing.CurTime;
            }
            else if (note.MidiCommand is RobustMidiCommand.NoteOn or RobustMidiCommand.NoteOff)
                musician.Keys.Remove(key);
            else
                continue;

            musician.Last = _timing.CurTime;
        }
    }

    /// <summary>Keeps what is played, for a breath from now and the other side of the world.</summary>
    private void Keep(EntityUid ground, Entity<WGMusicianComponent> musician, WGNotesPlayedEvent played, TimeSpan now)
    {
        if (!TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        if (!_canon.TryAcross(_transform.GetMapCoordinates(musician), out var across))
        {
            Close(musician);
            return;
        }

        var music = EnsureComp<WGCathedralMusicComponent>(ground);
        if (musician.Comp.Kept == null)
        {
            if (music.Echoes.Count >= MostEchoes || !TryComp<InstrumentComponent>(played.Instrument, out var like))
                return;

            var instrument = SpawnAttachedTo(Echo, new EntityCoordinates(ground, across));
            _instruments.WgTune(instrument, like);
            musician.Comp.Kept = new WGEcho { At = across - layer.Centre, Instrument = instrument };
            music.Echoes.Add(musician.Comp.Kept);
            _log.Add(LogType.Instrument, LogImpact.Low, $"{ToPrettyString(musician):player} plays {ToPrettyString(played.Instrument):instrument} on the Shard, and {ToPrettyString(instrument):echo} plays it again a breath later");
        }

        musician.Comp.Kept.Notes.Enqueue((now + After, played.Notes));
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var t = WGCathedralBreath.At(now);
        // The bell has rung, and is over.
        var rung = _t >= WGCathedralBreath.Stroke && t < WGCathedralBreath.Stroke;
        _t = t;
        if (_world.TryGetGround(out var ground) && TryComp<WGCathedralMusicComponent>(ground, out var music) && music.Echoes.Count > 0)
            PlayAgain(ground.Value, music, now);

        if (rung)
            Rung();

        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Look);
        var players = EntityQueryEnumerator<WGMusicianComponent>();
        while (players.MoveNext(out var uid, out var musician))
        {
            GoOn((uid, musician), ground?.Owner, now);
        }

        var listeners = EntityQueryEnumerator<WGListeningComponent>();
        while (listeners.MoveNext(out var uid, out var listening))
        {
            Listen((uid, listening), now);
        }
    }

    private void GoOn(Entity<WGMusicianComponent> ent, EntityUid? ground, TimeSpan now)
    {
        var musician = ent.Comp;
        if (!TryComp<WGCathedralVisitorComponent>(ent, out var visitor) || ground == null || Transform(ent).MapUid != ground)
        {
            // Dead, aboard and away, or of the Choir now. Nobody has anything against whoever isn't there.
            LetGo(ent, null);
            RemCompDeferred<WGMusicianComponent>(ent);
            Close(musician);
            return;
        }

        if (musician.Waits is { } until)
        {
            if (now >= until)
                Wake(ent, visitor);
            return;
        }

        if (!musician.Plays)
            return;

        var quiet = now - musician.Last;
        if (quiet < Ends || musician.Keys.Count > 0 && quiet < EndsHeld && CompOrNull<InstrumentComponent>(musician.Instrument)?.Playing == true)
        {
            Call(ent, ground.Value, now);
            if (Listeners(ent).Any())
                _drift.Add(ent, Drift * (float) Look.TotalSeconds, WGDriftFlavour.Unmooring);
            return;
        }

        musician.Plays = false;
        musician.Keys.Clear();
        Close(musician);
        if (!Listeners(ent).Any())
            return;

        if (_chapels.Kept(WGCathedralChapelKind.Belfry) && (OnTheBell(musician.Fell) || OnTheBell(musician.Last)))
        {
            // That is how a tune ends here.
            LetGo(ent, visitor, WGSuspicion.RightAnswer);
            return;
        }

        // They think that it is coming round again.
        musician.Waits = now + (_chapels.Kept(WGCathedralChapelKind.Belfry) ? After + After : NoBell);
        _hints.Tell(ent, WGCathedralHint.Tune);
    }

    /// <summary>What is kept of a tune is all there will be of it.</summary>
    private static void Close(WGMusicianComponent musician)
    {
        if (musician.Kept is { } kept)
            kept.Open = false;
        musician.Kept = null;
    }

    private IEnumerable<EntityUid> Listeners(EntityUid to)
    {
        var all = EntityQueryEnumerator<WGListeningComponent>();
        while (all.MoveNext(out var uid, out var listening))
        {
            if (listening.To == to)
                yield return uid;
        }
    }

    /// <summary>The bell is over. Those who waited for the rest of a tune know now that there isn't any.</summary>
    private void Rung()
    {
        var players = EntityQueryEnumerator<WGMusicianComponent, WGCathedralVisitorComponent>();
        while (players.MoveNext(out var uid, out var musician, out var visitor))
        {
            if (musician.Waits != null)
                Wake((uid, musician), visitor);
        }
    }

    /// <summary>Their eyes open.</summary>
    private void Wake(Entity<WGMusicianComponent> ent, WGCathedralVisitorComponent visitor)
    {
        ent.Comp.Waits = null;
        LetGo(ent, visitor, NoEnd);
    }

    /// <summary>Sends the listeners of a player back to what they were doing, adding to their suspicion if it is given.</summary>
    private void LetGo(EntityUid ent, WGCathedralVisitorComponent? visitor, float amount = 0f)
    {
        foreach (var uid in Listeners(ent).ToArray())
        {
            RemComp<WGListeningComponent>(uid);
            if (visitor == null || amount == 0f)
                continue;

            if (amount > 0f)
                _table.SetEyes(uid, true);
            _news.Raise(uid, (ent, visitor), amount);
        }
    }

    private void OnShutdown(Entity<WGListeningComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _commands.Clear(ent, Issuer);
        if (TryComp<WGTimetableWalkerComponent>(ent, out var walker))
            _table.Trouble((ent, walker));
        if (_world.TryGetGround(out var ground))
            EnsureComp<WGCathedralMusicComponent>(ground.Value).Knows.Add((ent, ent.Comp.To));
    }

    /// <summary>Has everybody near who has nothing better to do come and listen.</summary>
    private void Call(EntityUid to, EntityUid ground, TimeSpan now)
    {
        var at = _transform.GetWorldPosition(to);
        var taken = new List<Vector2>();
        foreach (var uid in Listeners(to))
        {
            taken.Add(_transform.ToWorldPosition(Comp<WGListeningComponent>(uid).Place));
        }

        var knows = EnsureComp<WGCathedralMusicComponent>(ground).Knows;
        var all = EntityQueryEnumerator<WGPilgrimComponent, WGWatcherComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out _, out var watcher, out var xform))
        {
            if (taken.Count >= MostListen)
                return;

            var here = _transform.GetWorldPosition(xform);
            var off = (here - at).Length();
            if (off > Carries || xform.MapUid != ground || knows.Contains((uid, to)) || !IsFree(uid, watcher) || off > ThroughWalls && !_senses.CanSeeEntity(uid, to, Carries + 1f)
                || watcher.Beadle && !_senses.CanSeeEntity(uid, to, Carries + 1f) || PlaceFor(ground, at, here, taken) is not { } place)
                continue;

            taken.Add(place);
            var listening = AddComp<WGListeningComponent>(uid);
            (listening.To, listening.Place, listening.Since) = (to, new EntityCoordinates(ground, place), now);
            if (TryComp<WGTimetableWalkerComponent>(uid, out var walker))
                _table.Lose((uid, walker));
            _table.SetEyes(uid, watcher.Beadle);
            _commands.Command(uid, MobCommand.Retreat(listening.Place, There / 2f, issuer: Issuer, priority: MobCommand.Encounter));
        }
    }

    /// <summary>Whether one of the Shard's people can leave what they are at for a tune.</summary>
    private bool IsFree(EntityUid uid, WGWatcherComponent watcher)
    {
        if (!_mobs.IsAlive(uid) || HasComp<WGListeningComponent>(uid) || HasComp<WGCathedralKeeperComponent>(uid) || HasComp<WGHoundComponent>(uid) || HasComp<WGRunnerComponent>(uid)
            || HasComp<WGKeptWalkerComponent>(uid) || HasComp<WGTakenBackComponent>(uid) || _dissenters.IsAwake(uid) || _procession.Covers(uid)
            || watcher.Known.Values.Any(value => value >= WGSuspicion.Hunted) || _commands.TryGetCommand(uid, out _, out var issuer) && issuer != WGCathedralGarrisonSystem.Posted)
            return false;

        return !TryComp<WGTimetableWalkerComponent>(uid, out var walker)
               || !walker.Led && (walker.Squad < 0 || CompOrNull<WGTimetableComponent>(walker.Ground)?.Sent.Contains(walker.Squad) != true);
    }

    /// <summary>A free place to stand, as near as can be to the side somebody comes from.</summary>
    private Vector2? PlaceFor(EntityUid ground, Vector2 at, Vector2 from, List<Vector2> taken)
    {
        var side = (from - at).LengthSquared() > 0.01f ? (from - at).ToAngle() : Angle.Zero;
        for (var step = 0; step < 24; step++)
        {
            var turn = (step + 1) / 2 * (step % 2 == 0 ? 1 : -1) * Math.Tau / 24;
            var place = at + (side + turn).ToVec() * (step % 3 == 0 ? Nearest : step % 3 == 1 ? Furthest : (Nearest + Furthest) / 2f);
            if (taken.All(other => (other - place).Length() >= Apart) && _squads.IsClear(ground, place))
                return place;
        }

        return null;
    }

    /// <summary>What somebody who listens does now: go there, stand there, and after two breaths know it.</summary>
    private void Listen(Entity<WGListeningComponent> ent, TimeSpan now)
    {
        var listening = ent.Comp;
        if (TerminatingOrDeleted(listening.To) || !_mobs.IsAlive(ent))
        {
            RemCompDeferred<WGListeningComponent>(ent);
            return;
        }

        if (TryComp<WGTimetableWalkerComponent>(ent, out var walker))
            _table.Trouble((ent, walker));

        // They have it now, whatever anybody plays.
        if (now - listening.Since >= Learns && CompOrNull<WGMusicianComponent>(listening.To)?.Plays != false)
        {
            RemComp<WGListeningComponent>(ent);
            _chat.TryEmoteWithChat(ent, Hum);
            return;
        }

        if (!listening.There)
        {
            listening.There = (_transform.GetWorldPosition(ent) - _transform.ToWorldPosition(listening.Place)).Length() <= There;
            if (!listening.There)
            {
                if (_commands.Kind(ent) == MobCommandKind.None)
                    _commands.Command(ent, MobCommand.Retreat(listening.Place, There / 2f, issuer: Issuer, priority: MobCommand.Encounter));
                return;
            }
        }

        // A beadle has the mind of a crewman, who goes about his work when he is only told to stand down.
        _commands.Command(ent, HasComp<WGCrewComponent>(ent)
            ? MobCommand.Hold(listening.Place, There, Stands, Issuer, MobCommand.Encounter) with { Fight = false }
            : MobCommand.StandDown(Stands, Issuer, MobCommand.Encounter));
        _face.TryFaceCoordinates(ent, _transform.GetWorldPosition(listening.To));
    }

    /// <summary>Plays what was played a breath ago, where it is due, to whoever comes.</summary>
    private void PlayAgain(Entity<WGCathedralLandComponent> ground, WGCathedralMusicComponent music, TimeSpan now)
    {
        for (var i = music.Echoes.Count - 1; i >= 0; i--)
        {
            var echo = music.Echoes[i];
            if (TerminatingOrDeleted(echo.Instrument) || !_chapels.Kept(WGCathedralChapelKind.OrganLoft))
            {
                End(music, i);
                continue;
            }

            while (echo.Notes.TryPeek(out var next) && now >= next.When)
            {
                echo.Notes.Dequeue();
                if (!echo.Playing)
                {
                    echo.Playing = true;
                    _instruments.WgPlay(echo.Instrument, true);
                }

                _instruments.WgSend(echo.Instrument, next.Notes);
                echo.Ends = now + Ends + Ends;
            }

            if (echo.Playing && now >= _next)
                Call(echo.Instrument, ground, now);
            if (!echo.Open && echo.Notes.Count == 0 && now >= echo.Ends)
                End(music, i);
        }
    }

    private void End(WGCathedralMusicComponent music, int index)
    {
        var echo = music.Echoes[index];
        music.Echoes.RemoveAt(index);
        LetGo(echo.Instrument, null);
        if (TerminatingOrDeleted(echo.Instrument))
            return;

        _instruments.WgPlay(echo.Instrument, false);
        QueueDel(echo.Instrument);
    }
}
