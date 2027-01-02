using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Cathedral.Sight;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.Cathedral.World;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Shared._DV.TapeRecorder;
using Content.Shared._DV.TapeRecorder.Components;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Dataset;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Crypts;

/// <summary>The recorders in the crypts that can be taken, and what is on them. Taking one silences the shelves near it.</summary>
public sealed partial class WGCryptBoxSystem : EntitySystem
{
    /// <summary>How many there are of each kind at most: of those on the roads each rising, and of ships and players in a round.</summary>
    public const int Pilgrims = 6, Ships = 8, Joined = 6;

    /// <summary>Lines on the box of somebody on the roads.</summary>
    private const int PilgrimLines = 3;

    /// <summary>Tiles between two of them, and from the round room and the foot of a stair.</summary>
    private const float Apart = 12f, FromRoom = 10f, FromStair = 6f;

    /// <summary>Tiles a box stands from the middle of its tile towards the shelf, and from its place at which it has been taken.</summary>
    private const float Aside = 0.3f, Taken = 0.75f;

    private static readonly EntProtoId Box = "WGCryptRecorder", ShipBox = "WGCryptRecorderShip";
    private static readonly ProtoId<DatasetPrototype> Men = "names_first_male", Women = "names_first_female", Last = "names_last";
    private static readonly Vector2i[] Beside = { Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right };

    /// <summary>Seconds a line takes, and between two looks at all of them.</summary>
    public static readonly TimeSpan LineTakes = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _logs = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralShipLogSystem _ships = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WGCathedralSystem _cathedral = default!;
    [Dependency] private WGKeptWalkSystem _walks = default!;
    [Dependency] private WGLastRecorderSystem _recorder = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    /// <summary>Where boxes were taken, whether or not something talks there now.</summary>
    private readonly List<Vector2i> _taken = new();

    /// <summary>The ships and players who have had theirs.</summary>
    private readonly HashSet<WGLostShip> _hadShips = new();
    private readonly HashSet<string> _hadJoined = new();
    private readonly List<(Vector2i Tile, Vector2i Shelf)> _places = new();
    private readonly HashSet<Entity<TapeRecorderComponent>> _tapes = new();
    private int _sets;
    private bool _due;
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent((ref WGCathedralBuiltEvent args) => _chores.Add(args.Ground, OnBuilt));
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Reset());
        SubscribeLocalEvent<WGRecorderComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<WGRecorderComponent, ExaminedEvent>(OnExamined);
    }

    private void Reset()
    {
        _taken.Clear();
        _hadShips.Clear();
        _hadJoined.Clear();
        _places.Clear();
        _sets = 0;
        _due = false;
    }

    private void OnBuilt(Entity<WGCathedralLandComponent> ground)
    {
        _taken.Clear();
        _places.Clear();
        _due = true;
        if (ground.Comp is not { Below: { } below, Plan: { } plan })
            return;

        EnsureComp<WGCryptGapsComponent>(below);
        foreach (var (tile, cell) in plan.Crypts)
        {
            if (cell != WGCathedralCell.Passage || (tile - plan.RoundRoom).Length < FromRoom || plan.WaysDown.Any(stair => (stair.Tile - tile).Length < FromStair))
                continue;

            foreach (var side in Beside)
            {
                if (plan.Crypts.GetValueOrDefault(tile + side) != WGCathedralCell.Shelf)
                    continue;

                _places.Add((tile, side));
                break;
            }
        }

        // The plan's own order is nobody's business.
        _random.Shuffle(_places);
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Up)
            _due = true;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        if (_places.Count == 0 || !_table.TryGetTable(out var ground) || !TryComp<WGCathedralLandComponent>(ground, out var land) || land.Below is not { } below)
            return;

        if (_due || _hadJoined.Count < Joined && _cathedral.Joined.Any(voice => !_hadJoined.Contains(voice.Name)))
        {
            _due = false;
            Lay(ground.Value, land, below);
        }

        Look(below);
    }

    /// <summary>Brings down whatever there is to bring down: six from the roads, and one for each ship and player that hasn't one yet.</summary>
    private void Lay(Entity<WGTimetableComponent> ground, WGCathedralLandComponent land, EntityUid below)
    {
        var standing = new List<Vector2i>(_taken);
        var walks = new HashSet<int>();
        var pilgrims = 0;
        var boxes = AllEntityQuery<WGRecorderComponent>();
        while (boxes.MoveNext(out _, out var box))
        {
            if (box.Walks >= 0)
                walks.Add(box.Walks);
            if (box.Stands is not { } stands)
                continue;

            standing.Add(stands);
            if (box.Kind == WGRecorderKind.Pilgrim)
                pilgrims++;
        }

        foreach (var ship in _ships.Lost())
        {
            if (_hadShips.Count >= Ships || ship.First.Count == 0 || _hadShips.Contains(ship) || Stand(ShipBox) is not { } box)
                continue;

            _hadShips.Add(ship);
            box.Comp.Kind = WGRecorderKind.Ship;
            box.Comp.Whose = ship.Name;
            foreach (var (who, line) in ship.First)
            {
                box.Comp.Lines.Add((who, line.Length > WGCathedralSystem.Longest ? line[..WGCathedralSystem.Longest] : line));
            }
        }

        foreach (var voice in _cathedral.Joined)
        {
            if (_hadJoined.Count >= Joined || _hadJoined.Contains(voice.Name) || Stand(Box) is not { } box)
                continue;

            _hadJoined.Add(voice.Name);
            box.Comp.Kind = WGRecorderKind.Joined;
            box.Comp.Whose = voice.Name;
            box.Comp.Body = voice.Body;
            box.Comp.Lines.AddRange(voice.Lines.Select(line => (voice.Name, line)));
        }

        var free = Enumerable.Range(0, ground.Comp.Table!.Beadles).Where(line => !ground.Comp.Gone[line] && !walks.Contains(line)).ToList();
        for (; pilgrims < Pilgrims && free.Count > 0; pilgrims++)
        {
            if (Stand(Box) is not { } box)
                break;

            var line = _random.PickAndTake(free);
            var set = _sets++ % Pilgrims + 1;
            var first = WGTimetableSystem.SexOf(ground.Comp.Table.Lines[line].Seed) == Sex.Male ? Men : Women;
            box.Comp.Kind = WGRecorderKind.Pilgrim;
            box.Comp.Whose = $"{_random.Pick(_proto.Index(first).Values)} {_random.Pick(_proto.Index(Last).Values)}";
            box.Comp.Walks = line;
            box.Comp.Set = set;
            for (var i = 1; i <= PilgrimLines; i++)
            {
                box.Comp.Lines.Add((box.Comp.Whose, Loc.GetString($"wg-cathedral-recorder-{set}-{i}")));
            }
        }

        Entity<WGRecorderComponent>? Stand(EntProtoId proto)
        {
            foreach (var (tile, side) in _places)
            {
                if (standing.Any(other => (other - (land.Origin + tile)).Length < Apart))
                    continue;

                var at = land.Origin + tile;
                standing.Add(at);
                var uid = SpawnAtPosition(proto, new EntityCoordinates(below, at + new Vector2(0.5f, 0.5f) + new Vector2(side.X, side.Y) * Aside));
                var comp = Comp<WGRecorderComponent>(uid);
                comp.Stands = at;
                return (uid, comp);
            }

            return null;
        }
    }

    /// <summary>Which have been taken, which are near whoever is on them, and where something talks in the place of one that is gone.</summary>
    private void Look(EntityUid below)
    {
        var talk = new List<Vector2>();
        var boxes = EntityQueryEnumerator<WGRecorderComponent, TransformComponent>();
        while (boxes.MoveNext(out var uid, out var box, out var xform))
        {
            if (box.Stands is { } stands && (xform.ParentUid != below || (xform.LocalPosition - stands - new Vector2(0.5f, 0.5f)).Length() > Taken))
            {
                box.Stands = null;
                _taken.Add(stands);
            }

            if (xform.ParentUid == below)
                talk.Add(xform.LocalPosition);

            if (box.Kind != WGRecorderKind.Ship)
                _appearance.SetData(uid, WGRecorderVisuals.Light, Near(uid, Owner(box), Knows) ? WGRecorderLight.White : WGRecorderLight.Amber);
        }

        if (!TryComp<WGCryptGapsComponent>(below, out var gaps) || _taken.Count == 0)
            return;

        var quiet = _taken.Where(tile => !Talks(below, tile, talk)).ToList();
        if (quiet.SequenceEqual(gaps.Gaps))
            return;

        gaps.Gaps = quiet;
        Dirty(below, gaps);
    }

    /// <summary>Whether something talks where a box was: another of them, or any tape recorder that is playing.</summary>
    private bool Talks(EntityUid below, Vector2i tile, List<Vector2> boxes)
    {
        var middle = tile + new Vector2(0.5f, 0.5f);
        if (boxes.Any(at => (at - middle).Length() <= WGCryptVoices.Gap))
            return true;

        _tapes.Clear();
        _lookup.GetEntitiesInRange(new EntityCoordinates(below, middle), WGCryptVoices.Gap, _tapes);
        return _tapes.Any(tape => tape.Comp.Mode == TapeRecorderMode.Playing);
    }

    private void OnUse(Entity<WGRecorderComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Play(ent, args.User);
    }

    /// <summary>Plays the next line, aloud. It counts as said by whoever holds it.</summary>
    public bool Play(Entity<WGRecorderComponent> ent, EntityUid by)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.Next || ent.Comp.Lines.Count == 0)
            return false;

        ent.Comp.Next = now + LineTakes;
        var (who, line) = ent.Comp.Lines[ent.Comp.Played++ % ent.Comp.Lines.Count];
        _chat.TrySendInGameICMessage(ent, line, InGameICChatType.Speak, ChatTransmitRange.GhostRangeLimit, nameOverride: who, checkRadioPrefix: false, ignoreActionBlocker: true);
        _news.Heard(by, WGSuspicion.Word, WGSuspicion.WordReach);
        _logs.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(by):user} played {ToPrettyString(ent):recorder}, {who}: {line}");
        Reaches(ent, by, now);
        return true;
    }

    private void OnExamined(Entity<WGRecorderComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Whose.Length > 0)
            args.PushMarkup(Loc.GetString("wg-cathedral-recorder-name", ("name", FormattedMessage.EscapeText(ent.Comp.Whose))));
        if (ent.Comp.Kind != WGRecorderKind.Ship && Near(ent, Owner(ent.Comp), Knows))
            args.PushMarkup(Loc.GetString("wg-cathedral-recorder-white"));
    }

    /// <summary>Empties every box that has somebody's words or name on it, and forgets what they said. Returns how many there were.</summary>
    public int Clear(string name)
    {
        _cathedral.ForgetWords(name);
        _recorder.Forget(name);
        _ships.Forget(name);
        _walks.ForgetWords(name);
        var count = 0;
        // Also those that were carried off to a ship or a station in stasis.
        var boxes = AllEntityQuery<WGRecorderComponent>();
        while (boxes.MoveNext(out _, out var box))
        {
            var said = box.Lines.RemoveAll(line => string.Equals(line.Who, name, StringComparison.OrdinalIgnoreCase));
            var theirs = string.Equals(box.Whose, name, StringComparison.OrdinalIgnoreCase);
            if (theirs)
            {
                box.Whose = string.Empty;
                box.Lines.Clear();
            }

            if (said > 0 || theirs)
                count++;
        }

        return count;
    }
}
