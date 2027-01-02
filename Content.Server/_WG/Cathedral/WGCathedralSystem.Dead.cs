using Robust.Shared.Random;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Cathedral.Returned;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Remade.Betrayal;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Cathedral;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral;

/// <summary>Records player deaths for the Wall of Names (saved) and this round's dead, what players said for the confessional, and gear lost in the Coda.</summary>
public sealed partial class WGCathedralSystem
{
    private const int PageSize = 40;

    [Dependency] private MobStateSystem _mobs = default!;

    /// <summary>The furthest page anybody can ask for, and the longest name they can look for.</summary>
    private const int MostPages = 100_000, LongestQuery = 64;
    private const int LinesKept = 30, AboardKept = 80;

    /// <summary>Lines that are kept of what somebody said before they joined the Choir, and letters of anything that is said again.</summary>
    private const int Before = 5;
    public const int Longest = 90;

    /// <summary>How often something else that was said is tried when the first names somebody who is alive.</summary>
    private const int Tries = 4;

    private static readonly string[] GearSlots = { "back", "belt", "outerClothing", "head" };

    /// <summary>How long a death waits before it goes on the Wall, so a body taken into cryo isn't counted.</summary>
    private static readonly TimeSpan DeathSettle = TimeSpan.FromSeconds(30);

    /// <summary>A death this round, or a soul lost to the Choir (which counts no death).</summary>
    private sealed class Death(string name, TimeSpan when, string cause, bool coda, WGFate fate = WGFate.Fell)
    {
        public readonly string Name = name;
        public readonly TimeSpan When = when;
        public readonly string Cause = cause;
        public readonly bool Coda = coda;
        public WGFate Fate = fate;

        /// <summary>Where in the sector it was, or null if it was in no part of it.</summary>
        public Vector2? At;
    }

    /// <summary>How many names of those before are read when a world is built.</summary>
    private const int WallKnown = 200;

    private readonly List<string> _wall = new();
    private readonly List<Death> _deaths = new();

    /// <summary>Whom the database has been asked about this round.</summary>
    private readonly Dictionary<string, Task<bool>> _looked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Readers whose page is being read, and what each has asked for since.</summary>
    private readonly Dictionary<EntityUid, (EntityUid Panel, int Page, string Query)?> _reading = new();

    /// <summary>The last thing that is being written to the Wall.</summary>
    private Task _writing = Task.CompletedTask;

    /// <summary>Deaths still settling: the body, its player, and the death that goes on the Wall once it has.</summary>
    private readonly List<(EntityUid Body, NetUserId User, Death Death)> _pending = new();
    private readonly Dictionary<string, List<string>> _lines = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What was last said aboard a station, and by whom.</summary>
    private readonly List<(string Name, string Line)> _aboard = new();
    private readonly HashSet<string> _dead = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<WGJoinedVoice> _joined = new();
    private readonly List<(EntityUid Booth, TimeSpan At, string Speaker)> _confessions = new();
    private readonly List<(EntityUid Body, TimeSpan At)> _relics = new();

    private void InitializeDead()
    {
        SubscribeLocalEvent((ref WGCathedralBuiltEvent _) => ReadWall());
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<CryosleepEnterEvent>(OnCryosleep);
        SubscribeLocalEvent<WGRemadeRisenEvent>(OnRemadeRisen);
        SubscribeLocalEvent<WGChoirMemberComponent, ComponentStartup>(OnChoirJoined);
        SubscribeLocalEvent<WGCathedralOssuarySkullComponent, ExaminedEvent>(OnSkullExamined);
        SubscribeLocalEvent<WGCathedralLecternComponent, ExaminedEvent>(OnLecternExamined);
        Subs.BuiEvents<WGCathedralNamePanelComponent>(WGWallOfNamesUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnNamesOpened);
            subs.Event<WGWallOfNamesPageMessage>(OnNamesPage);
        });
    }

    /// <summary>The characters who have died this round, in the order they first died. The Coda's sites read it too.</summary>
    public IReadOnlyList<string> DeadThisRound()
    {
        return _deaths.Where(d => d.Fate != WGFate.Choir).Select(d => d.Name).Distinct().ToList();
    }

    /// <summary>The same, each with where in the sector they first fell.</summary>
    public List<(string Name, Vector2? At)> FallenThisRound()
    {
        return _deaths.Where(death => death.Fate != WGFate.Choir).DistinctBy(death => death.Name).Select(death => (death.Name, death.At)).ToList();
    }

    /// <summary>Whether a character has died before, in this round or any other: whether their name is on the Wall.</summary>
    public Task<bool> IsOnTheWall(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || HasLost(name))
            return Task.FromResult(!string.IsNullOrWhiteSpace(name));

        if (!_looked.TryGetValue(name, out var found) || found.IsFaulted)
            _looked[name] = found = _db.HasCathedralNameAsync(name);
        return found;
    }

    /// <summary>Some of those who were on the Wall when the world was built, the latest first.</summary>
    public IReadOnlyList<string> Wall => _wall;

    /// <summary>Whether somebody is on the Wall whose place could be kept for another.</summary>
    public bool HasLost(string name) => _wall.Contains(name) || _deaths.Any(death => death.Name == name && death.Fate != WGFate.Choir);

    /// <summary>Somebody who was lost has come home. Their name is off the Wall for good, or for as long as they live.</summary>
    public void CameHome(string name)
    {
        _wall.RemoveAll(one => string.Equals(one, name, StringComparison.OrdinalIgnoreCase));
        _deaths.RemoveAll(death => string.Equals(death.Name, name, StringComparison.OrdinalIgnoreCase));
        _dead.Remove(name);
        _looked.Remove(name);
        Write(() => _db.SetCathedralHomeAsync(name));
        RefreshOpenWalls();
        var ev = new WGCameHomeEvent(name);
        RaiseLocalEvent(ref ev);
    }

    private async void ReadWall()
    {
        try
        {
            var (names, _) = await _db.GetCathedralNamesAsync(0, WallKnown, string.Empty);
            _wall.Clear();
            _wall.AddRange(names.Where(name => name.Fate != WGFate.Choir).Select(name => name.Name).Distinct());
        }
        catch (Exception e)
        {
            Log.Error($"The Wall of Names could not be read: {e}");
        }
    }

    /// <summary>Where this round's dead fell in the Shard's sector. It rises near where they lie thickest.</summary>
    public List<(Vector2 At, float Weight)> DeathPlaces()
    {
        var places = new List<(Vector2, float)>();
        foreach (var death in _deaths)
        {
            if (death is { At: { } at, Fate: not WGFate.Choir })
                places.Add((at, 1f));
        }

        return places;
    }

    /// <summary>Those who joined the Choir this round and had said something before that.</summary>
    public IReadOnlyList<WGJoinedVoice> Joined => _joined;

    /// <summary>Forgets everything that a character has said this round.</summary>
    public void ForgetWords(string name)
    {
        _lines.Remove(name);
        _aboard.RemoveAll(said => string.Equals(said.Name, name, StringComparison.OrdinalIgnoreCase));
        _joined.RemoveAll(voice => string.Equals(voice.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private void ResetDead()
    {
        // It ends with some of them not settled yet, and they died in it all the same.
        foreach (var (_, _, death) in _pending)
        {
            if (!_kept.TornOut(death.Name))
                Record(death);
        }

        _looked.Clear();
        _wall.Clear();
        _joined.Clear();
        _deaths.Clear();
        _pending.Clear();
        _lines.Clear();
        _aboard.Clear();
        _dead.Clear();
        _confessions.Clear();
        _relics.Clear();
    }

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        // People, and not whatever else a ghost has slipped into.
        if (args.NewMobState != MobState.Dead || !HasComp<ActorComponent>(args.Target)
            || !HasComp<HumanoidAppearanceComponent>(args.Target) && !HasComp<BorgChassisComponent>(args.Target))
            return;

        // The song gets its own up again. They went on the Wall when they joined, and their gear stays with them.
        if (HasComp<WGChoirMemberComponent>(args.Target))
            return;

        // Whoever came back as a pilgrim is on it already, under the name they had.
        if (HasComp<WGPilgrimComponent>(args.Target))
            return;

        var coda = Transform(args.Target).MapUid is { } map
                   && (_world.OnWorld(map) || _lattice.Locate(map, _transform.GetWorldPosition(args.Target)).Band >= 4);
        var user = Comp<ActorComponent>(args.Target).PlayerSession.UserId;
        _pending.Add((args.Target, user, new Death(Name(args.Target), _timing.CurTime, Cause(args.Target), coda)
        {
            At = _world.SectorPosition(args.Target),
        }));
    }

    /// <summary>Going into cryo is leaving, not dying: a death still settling is struck.</summary>
    private void OnCryosleep(CryosleepEnterEvent args)
    {
        if (args.User is { } user)
            _pending.RemoveAll(p => p.User == user);
    }

    /// <summary>Puts a settled death on the Wall and into this round's record.</summary>
    private void Settle(EntityUid body, Death death)
    {
        // The page it would have gone on isn't in the book.
        if (_kept.TornOut(death.Name))
            return;

        _deaths.Add(death);
        _dead.Add(death.Name);
        if (death.Coda)
            _relics.Add((body, _timing.CurTime + TimeSpan.FromSeconds(30)));

        Record(death);
        RefreshOpenWalls();
    }

    private void Record(Death death)
    {
        var (name, cause, fate, round) = (death.Name, death.Cause, death.Fate, _ticker.RoundId);
        Write(() => _db.RecordCathedralDeathAsync(name, round, cause));
        if (fate != WGFate.Fell)
            Write(() => _db.SetCathedralFateAsync(name, round, fate, cause));
    }

    /// <summary>Writes to the Wall one thing after the other: a fate has to find the death it belongs to.</summary>
    private void Write(Func<Task> what)
    {
        _writing = After(_writing, what);
    }

    private async Task After(Task before, Func<Task> what)
    {
        await before;
        try
        {
            await what();
        }
        catch (Exception e)
        {
            Log.Error($"The Wall of Names could not be written to: {e}");
        }
    }

    /// <summary>A dead character who rises Remade is remembered as such.</summary>
    private void OnRemadeRisen(ref WGRemadeRisenEvent args)
    {
        var name = Name(args.Corpse);
        foreach (var (_, _, pending) in _pending)
        {
            if (pending.Name == name)
                pending.Fate = WGFate.Remade;
        }

        var settled = _deaths.FindLast(d => d.Name == name && d.Fate == WGFate.Fell);
        if (settled == null)
            return;

        settled.Fate = WGFate.Remade;
        var round = _ticker.RoundId;
        Write(() => _db.SetCathedralFateAsync(name, round, WGFate.Remade, settled.Cause));
        RefreshOpenWalls();
    }

    /// <summary>A player who answers the Choir's song is lost too, and goes on the Wall without a death.</summary>
    private void OnChoirJoined(Entity<WGChoirMemberComponent> ent, ref ComponentStartup args)
    {
        if (!HasComp<ActorComponent>(ent))
            return;

        var was = CompOrNull<WGCathedralReturnedComponent>(ent)?.Was;
        var name = was ?? Name(ent);
        if (_deaths.Any(d => d.Name == name && d.Fate == WGFate.Choir))
            return;

        var cause = Loc.GetString("wg-cathedral-cause-choir");
        _deaths.Add(new Death(name, _timing.CurTime, string.Empty, false, WGFate.Choir));
        _looked.Remove(name);
        var round = _ticker.RoundId;
        Write(() => _db.SetCathedralFateAsync(name, round, WGFate.Choir, cause));
        RefreshOpenWalls();
        // Whoever came back from the dead has no recorder. It would tell others who they were.
        if (was == null && _lines.TryGetValue(name, out var said) && said.Count > 0)
            _joined.Add(new WGJoinedVoice(name, ent, said.TakeLast(Before).ToList()));
    }

    /// <summary>What killed someone, in a word: the damage group that did the most.</summary>
    private string Cause(EntityUid body)
    {
        if (!TryComp<DamageableComponent>(body, out var damage) || damage.DamagePerGroup.Count == 0)
            return Loc.GetString("wg-cathedral-cause-unknown");

        var worst = damage.DamagePerGroup.MaxBy(g => g.Value).Key;
        var key = $"wg-cathedral-cause-{worst.ToLowerInvariant()}";
        return Loc.TryGetString(key, out var text) ? text : Loc.GetString("wg-cathedral-cause-unknown");
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        if (HasComp<WGCathedralConfessionalComponent>(args.Source) || !args.IsVoiced())
            return;

        // What was whispered was meant for one person, and what is very long is never said again.
        if (HasComp<ActorComponent>(args.Source) && args.Channel == null && !args.IsWhisper && args.InCommon() && args.Message.Length <= Longest
            && !HasComp<WGPilgrimComponent>(args.Source))
        {
            var name = Name(args.Source);
            if (!_lines.TryGetValue(name, out var lines))
                _lines[name] = lines = new List<string>();
            lines.Add(args.Message);
            if (lines.Count > LinesKept)
                lines.RemoveAt(0);

            if (Transform(args.Source).GridUid is { } grid && _ships.IsStation(grid))
            {
                _aboard.Add((name, args.Message));
                if (_aboard.Count > AboardKept)
                    _aboard.RemoveAt(0);
            }
        }

        var now = _timing.CurTime;
        foreach (var booth in _lookup.GetEntitiesInRange<WGCathedralConfessionalComponent>(Transform(args.Source).Coordinates, 1.5f))
        {
            if (now < booth.Comp.Next)
                continue;

            booth.Comp.Next = now + TimeSpan.FromSeconds(8);
            _confessions.Add((booth.Owner, now + TimeSpan.FromSeconds(3), Name(args.Source)));
        }
    }

    /// <summary>Something said this round by somebody who has since died, other than <paramref name="but"/>, that names nobody who is alive. Null if there is nothing.</summary>
    public string? SaidByTheDead(string? but = null)
    {
        var living = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is { } mob && !HasComp<GhostComponent>(mob) && !HasComp<WGPilgrimComponent>(mob) && _mobs.IsAlive(mob))
                living.Add(Name(mob));
        }

        // Somebody who has been brought back can speak for themselves.
        var voices = _dead.Where(name => name != but && !living.Contains(name) && _lines.TryGetValue(name, out var said) && said.Count > 0).ToList();
        for (var i = 0; i < Tries && voices.Count > 0; i++)
        {
            var line = _random.Pick(_lines[_random.Pick(voices)]);
            if (!living.Any(name => WGCathedralNewsSystem.Names(line, name)))
                return line;
        }

        return null;
    }

    /// <summary>Something that somebody really said aboard a station this round, or null if nobody has said anything there.</summary>
    public string? SaidAboard() => _aboard.Count == 0 ? null : _random.Pick(_aboard).Line;

    private void UpdateDead(TimeSpan now)
    {
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var (body, _, death) = _pending[i];
            if (now - death.When < DeathSettle)
                continue;

            _pending.RemoveAt(i);
            Settle(body, death);
        }

        for (var i = _confessions.Count - 1; i >= 0; i--)
        {
            var (booth, at, speaker) = _confessions[i];
            if (now < at)
                continue;

            _confessions.RemoveAt(i);
            if (TerminatingOrDeleted(booth))
                continue;

            // An answer in the words of someone who has died, never the speaker's own.
            if (SaidByTheDead(speaker) is not { } line)
                continue;

            _chat.TrySendInGameICMessage(booth, line, InGameICChatType.Whisper, false,
                nameOverride: Loc.GetString("wg-cathedral-confessional-voice"));
        }

        for (var i = _relics.Count - 1; i >= 0; i--)
        {
            var (body, at) = _relics[i];
            if (now < at)
                continue;

            _relics.RemoveAt(i);
            TakeRelic(body);
        }
    }

    /// <summary>Takes one piece of a dead body's gear to a Reliquary case, if the body is still dead.</summary>
    private void TakeRelic(EntityUid body)
    {
        if (TerminatingOrDeleted(body) || !TryComp<Shared.Mobs.Components.MobStateComponent>(body, out var state)
            || state.CurrentState != MobState.Dead || !Cases().Any())
            return;

        foreach (var slot in GearSlots)
        {
            if (!_inventory.TryGetSlotEntity(body, slot, out var item) || !_inventory.TryUnequip(body, slot, true, true))
                continue;

            Shelve(item.Value);
            return;
        }
    }

    private IEnumerable<Entity<WGCathedralReliquaryComponent>> Cases()
    {
        var cases = EntityQueryEnumerator<WGCathedralReliquaryComponent>();
        while (cases.MoveNext(out var uid, out var stand))
        {
            yield return (uid, stand);
        }
    }

    /// <summary>Puts something into one of the Reliquary's cases. False if there are none.</summary>
    public bool Shelve(EntityUid item)
    {
        var cases = Cases().ToList();
        if (cases.Count == 0)
            return false;

        _reliquary.Put(_random.Pick(cases), item);
        return true;
    }

    private void OnSkullExamined(Entity<WGCathedralOssuarySkullComponent> ent, ref ExaminedEvent args)
    {
        var coda = _deaths.Where(d => d.Coda && d.Fate != WGFate.Choir).ToList();
        args.PushMarkup(ent.Comp.Index < coda.Count
            ? Loc.GetString("wg-cathedral-skull-name", ("name", FormattedMessage.EscapeText(coda[ent.Comp.Index].Name)))
            : Loc.GetString("wg-cathedral-skull-worn"));
    }

    private void OnLecternExamined(Entity<WGCathedralLecternComponent> ent, ref ExaminedEvent args)
    {
        var dead = _deaths.Where(d => d.Fate != WGFate.Choir).ToList();
        if (dead.Count == 0)
        {
            args.PushMarkup(Loc.GetString("wg-cathedral-lectern-blank"));
            return;
        }

        args.PushMarkup(Loc.GetString("wg-cathedral-lectern-heading"));
        foreach (var death in dead.TakeLast(6))
        {
            args.PushMarkup(Loc.GetString("wg-cathedral-lectern-line", ("name", FormattedMessage.EscapeText(death.Name)), ("cause", death.Cause),
                ("minutes", (int) (death.When - _ticker.RoundStartTimeSpan).TotalMinutes)));
        }
    }

    private void OnNamesOpened(Entity<WGCathedralNamePanelComponent> ent, ref BoundUIOpenedEvent args)
    {
        _ui.SetUiState(ent.Owner, WGWallOfNamesUiKey.Key, new WGWallOfNamesState { ThisRound = ThisRound() });
        // Their window asks for it too, but it can ask before it counts as open here.
        Ask(ent, args.Actor, 0, string.Empty);
    }

    private void OnNamesPage(Entity<WGCathedralNamePanelComponent> ent, ref WGWallOfNamesPageMessage args)
    {
        var query = args.Query.Trim();
        Ask(ent, args.Actor, Math.Clamp(args.Page, 0, MostPages), query.Length > LongestQuery ? query[..LongestQuery] : query);
    }

    /// <summary>One page at a time for each reader: what they asked for last is read once this one is.</summary>
    private void Ask(EntityUid panel, EntityUid reader, int page, string query)
    {
        if (_reading.ContainsKey(reader))
            _reading[reader] = (panel, page, query);
        else
            SendPage(panel, reader, page, query);
    }

    /// <summary>Sends whoever asked one page of the Wall, read from the database.</summary>
    private async void SendPage(EntityUid panel, EntityUid reader, int page, string query)
    {
        _reading[reader] = null;
        try
        {
            var (names, total) = await _db.GetCathedralNamesAsync(page, PageSize, query);
            var pages = Math.Max(1, (total + PageSize - 1) / PageSize);
            if (page >= pages)
            {
                page = pages - 1;
                (names, total) = await _db.GetCathedralNamesAsync(page, PageSize, query);
            }

            if (!TerminatingOrDeleted(panel) && !TerminatingOrDeleted(reader))
                _ui.ServerSendUiMessage(panel, WGWallOfNamesUiKey.Key, new WGWallOfNamesPage(names, total, page, pages), reader);
        }
        catch (Exception e)
        {
            Log.Error($"The Wall of Names could not be read: {e}");
        }

        if (_reading.Remove(reader, out var next) && next is { } asked && !TerminatingOrDeleted(asked.Panel) && !TerminatingOrDeleted(reader))
            SendPage(asked.Panel, reader, asked.Page, asked.Query);
    }

    /// <summary>This round's dead, newest first, one line each with how many times they died.</summary>
    private List<WGFallenEntry> ThisRound()
    {
        var choir = Loc.GetString("wg-cathedral-cause-choir");
        return _deaths
            .GroupBy(d => d.Name)
            .Select(g => new WGFallenEntry(g.Key, _ticker.RoundId,
                g.LastOrDefault(d => d.Cause != string.Empty)?.Cause ?? choir,
                g.Count(d => d.Cause != string.Empty),
                Loc.GetString("wg-cathedral-wall-minutes", ("minutes", (int) (g.Last().When - _ticker.RoundStartTimeSpan).TotalMinutes)),
                g.Max(d => d.Fate)))
            .OrderByDescending(e => _deaths.FindLastIndex(d => d.Name == e.Name))
            .ToList();
    }

    /// <summary>A death this round reaches every open window at once. The page somebody reads stays as it is.</summary>
    private void RefreshOpenWalls()
    {
        var panels = EntityQueryEnumerator<WGCathedralNamePanelComponent>();
        while (panels.MoveNext(out var uid, out _))
        {
            if (_ui.IsUiOpen(uid, WGWallOfNamesUiKey.Key))
                _ui.SetUiState(uid, WGWallOfNamesUiKey.Key, new WGWallOfNamesState { ThisRound = ThisRound() });
        }
    }
}

/// <summary>Raised broadcast when somebody who was lost has come home, and is off the Wall.</summary>
[ByRefEvent]
public readonly record struct WGCameHomeEvent(string Name);

/// <summary>What somebody was like before they joined the Choir: the last things they said aloud until then.</summary>
public sealed record WGJoinedVoice(string Name, EntityUid Body, List<string> Lines);
