using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Returned;
using Content.Server._WG.Cathedral.Sight;
using Content.Server._WG.Cathedral.World;
using Content.Server.Chat.Systems;
using Content.Server.Database;
using Content.Server.Doors.Systems;
using Content.Server.GameTicking;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Chat;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Land;

/// <summary>The people who wait in the close. There is one for each name on the Wall and each death this round, but for those who have a seat inside.</summary>
public sealed partial class WGStandingSystem : EntitySystem
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(5);

    /// <summary>How often a player is told who somebody is, and tiles to the corner of the widest screen.</summary>
    private static readonly TimeSpan TellEvery = TimeSpan.FromSeconds(0.4);
    private const float Sees = 18f;

    /// <summary>Tiles round the porch and the way up to it within which one of the Choir can call somebody in, and from the middle of the great doors to the last leaf of them.</summary>
    private const float Calls = 7f, Leaves = 6f;

    /// <summary>Places that are left for those who die this round.</summary>
    private const int Room = 300;

    [Dependency] private DoorSystem _doors = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralPewSystem _pews = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WGCathedralSystem _rites = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGHeadstoneSystem _stones = default!;
    [Dependency] private WGPlainWordsSystem _words = default!;

    /// <summary>Everybody who was lost before this round and isn't of the Choir, the first of them first, and the number of each.</summary>
    private readonly List<string> _names = new();
    private readonly Dictionary<string, int> _numbers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The names by their places as they are listened for, from those who are only made up to the last who was lost before this round.</summary>
    private readonly List<string> _listed = new();

    /// <summary>Those of them who have come home since.</summary>
    private readonly HashSet<string> _home = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<NetUserId, TimeSpan> _told = new();
    private TimeSpan _next;

    /// <summary>One of them has been called in since it last rose.</summary>
    private bool _called;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent((ref WGCathedralBuiltEvent _) => Read());
        SubscribeLocalEvent((ref WGCameHomeEvent args) => _home.Add(args.Name));
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<WGOneWayDoorComponent, ExaminedEvent>(OnDoorExamined);
        SubscribeNetworkEvent<WGStandingAskEvent>(OnAsk);
    }

    private async void Read()
    {
        _home.Clear();
        _told.Clear();
        _called = false;
        try
        {
            var names = await _db.GetCathedralLostAsync(_ticker.RoundId, WGStanding.Most - WGStanding.First - Room);
            _names.Clear();
            _numbers.Clear();
            _listed.Clear();
            foreach (var name in names)
            {
                if (_numbers.TryAdd(name, _names.Count))
                    _names.Add(name);
            }

            _listed.AddRange(Enumerable.Range(0, WGStanding.First).Select(_stones.MadeUp).Concat(_names).Select(WGCathedralNewsSystem.Said));
        }
        catch (Exception e)
        {
            Log.Error($"The names on the Wall couldn't be read: {e}");
        }
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = WGCathedralTurns.Next(_timing.CurTime, Every);
        Count();
    }

    /// <summary>Counts them, and finds each visitor their own place among them.</summary>
    private void Count()
    {
        if (!_world.TryGetGround(out var ground) || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        var fresh = _rites.DeadThisRound();
        var count = Math.Min(WGStanding.Most, WGStanding.First + _names.Count + fresh.Count);
        var seated = _pews.TryGet(out var nave)
            ? nave.Value.Comp.Seats.Select(seat => CompOrNull<WGCathedralPewComponent>(seat)?.Sitter?.Name).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>();
        var empty = new SortedSet<int>();
        // Whoever has died again is with the last of them.
        foreach (var name in seated.Concat(fresh).Concat(_home))
        {
            if (_numbers.TryGetValue(name, out var number))
                empty.Add(WGStanding.First + number);
        }

        for (var i = 0; i < fresh.Count; i++)
        {
            if (seated.Contains(fresh[i]))
                empty.Add(WGStanding.First + _names.Count + i);
        }

        if (layer.Standing != count || !layer.Empty.SequenceEqual(empty))
        {
            layer.Standing = count;
            layer.Empty = empty.ToList();
            Dirty(ground.Value.Owner, layer);
        }

        foreach (var (_, mob) in _world.Visitors())
        {
            if (!TryComp<WGShutEyesComponent>(mob, out var eyes))
                continue;

            Vector2i? own = Own(mob) is { } place && !empty.Contains(place) && place < count ? WGStanding.Tile(place) : null;
            if (eyes.Hollows == own)
                continue;

            eyes.Hollows = own;
            Dirty(mob, eyes);
        }
    }

    /// <summary>Who stands at a place, and whether they died this round. Null if nobody has it.</summary>
    public (string Name, bool Fresh)? At(int place)
    {
        if (place < WGStanding.First)
            return (_stones.MadeUp(place), false);

        place -= WGStanding.First;
        if (place < _names.Count)
            return (_names[place], false);

        return _rites.DeadThisRound().ElementAtOrDefault(place - _names.Count) is { } name ? (name, true) : null;
    }

    /// <summary>The place that somebody has among them, if they were ever lost.</summary>
    private int? Own(EntityUid mob)
    {
        var name = CompOrNull<WGCathedralReturnedComponent>(mob)?.Was ?? Name(mob);
        var fresh = _rites.DeadThisRound().ToList().FindIndex(one => string.Equals(one, name, StringComparison.OrdinalIgnoreCase));
        if (fresh >= 0)
            return WGStanding.First + _names.Count + fresh;

        return _numbers.TryGetValue(name, out var number) ? WGStanding.First + number : null;
    }

    private void OnAsk(WGStandingAskEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } mob || !_world.TryGetGround(out var ground) || Transform(mob).MapUid != ground.Value.Owner
            || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        var now = _timing.CurTime;
        var user = args.SenderSession.UserId;
        if (_told.TryGetValue(user, out var last) && now < last + TellEvery)
            return;

        _told[user] = now;
        if ((layer.Centre.Floored() + ev.Tile - _transform.GetWorldPosition(mob)).Length() > Sees || _sight.Of(mob) <= 0f
            || WGStanding.At(ev.Tile) is not { } place || place >= layer.Standing || layer.Empty.BinarySearch(place) >= 0 || At(place) is not { } who)
            return;

        var what = Own(mob) == place ? WGStandingWho.You : who.Fresh ? WGStandingWho.Fresh : WGStandingWho.Waiting;
        RaiseNetworkEvent(new WGStandingNameEvent(ev.Tile, who.Name, what), args.SenderSession);
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Up)
            _called = false;
    }

    /// <summary>Whether a place, from the middle of the church, is in its porch or before it.</summary>
    private static bool IsAtTheDoors(Vector2 at)
    {
        return Math.Abs(at.X - WGStanding.Doors.X) <= Calls && at.Y >= WGStanding.Porch.Y - Calls && at.Y <= WGStanding.Doors.Y + Calls;
    }

    /// <summary>One of the Choir who stands at the great doors calls somebody in, once each time it rises.</summary>
    private void OnSpoke(EntitySpokeEvent args)
    {
        if (!HasComp<ActorComponent>(args.Source) || !_world.IsChoir(args.Source) || !_world.TryGetGround(out var ground) || Transform(args.Source).MapUid != ground.Value.Owner
            || !TryComp<WGCathedralLayerComponent>(ground, out var layer)
            || !IsAtTheDoors(_transform.GetWorldPosition(args.Source) - layer.Centre)
            || !_pews.TryGet(out var nave) || Called(_words.Meant(args), layer) is not { } name)
            return;

        if (_called || !_world.TryGetWorld(out var world) || world.Value.Comp.Phase != WGCathedralPhase.Up)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-close-later"), args.Source, args.Source);
            return;
        }

        if (_pews.Seat(nave.Value, WGPewKind.Old, name) == null)
            return;

        _called = true;
        Count();
        _popup.PopupEntity(Loc.GetString("wg-cathedral-close-goes-in", ("name", name)), args.Source, args.Source, PopupType.Medium);
        foreach (var door in _lookup.GetEntitiesInRange<WGOneWayDoorComponent>(new EntityCoordinates(ground.Value, layer.Centre + WGStanding.Doors), Leaves))
        {
            if (!door.Comp.Toll && TryComp<DoorComponent>(door, out var leaf))
                _doors.TryOpen(door, leaf, quiet: true);
        }
    }

    /// <summary>Whoever of those who wait is named in full in what was said. Of two it is the longer name.</summary>
    private string? Called(string message, WGCathedralLayerComponent layer)
    {
        var said = WGCathedralNewsSystem.Said(message);
        // A name without a letter in it is two spaces.
        var (found, longest) = (-1, 2);
        for (var place = 0; place < layer.Standing; place++)
        {
            var name = place < _listed.Count ? _listed[place] : WGCathedralNewsSystem.Said(At(place)?.Name ?? string.Empty);
            if (name.Length > longest && said.Contains(name, StringComparison.Ordinal) && layer.Empty.BinarySearch(place) < 0)
                (found, longest) = (place, name.Length);
        }

        return found < 0 ? null : At(found)?.Name;
    }

    private void OnDoorExamined(Entity<WGOneWayDoorComponent> ent, ref ExaminedEvent args)
    {
        if (!ent.Comp.Toll && _world.IsChoir(args.Examiner) && _world.TryGetGround(out var ground) && TryComp<WGCathedralLayerComponent>(ground, out var layer)
            && Transform(ent).MapUid == ground.Value.Owner && IsAtTheDoors(_transform.GetWorldPosition(ent) - layer.Centre))
            args.PushText(Loc.GetString("wg-cathedral-close-door"));
    }
}
