using System.Linq;
using System.Numerics;
using Content.Server._WG.AiSight;
using Content.Server._WG.Cyborgs;
using Content.Shared._Rat.Overwatch;
using Content.Shared._WG.AiCockpit;
using Content.Shared._WG.AiCoreCell;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Content.Shared.Silicons.StationAi;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.AiCockpit;

/// <summary>
/// An AI searches its ship by name: rooms on its plan, machines that report to it, and people while a camera shows them.
/// Picking one moves its view there.
/// </summary>
public sealed partial class WGAiFindSystem : EntitySystem
{
    /// <summary>The longest text searched for, and the most results.</summary>
    private const int MaxText = 40;
    private const int MaxFound = 30;

    private static readonly TimeSpan SearchInterval = TimeSpan.FromSeconds(0.5);

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGAiAlarmSystem _alarms = default!;
    [Dependency] private WGAiSightSystem _sight = default!;

    private readonly Dictionary<EntityUid, Search> _searches = new();

    private sealed class Search
    {
        public TimeSpan Next;
        public List<Place> Places = new();
    }

    /// <summary>Something found. A room has a place, anything else is looked for again when it is picked.</summary>
    public readonly record struct Place(WGAiFoundKind Kind, string Name, EntityUid? Target, Vector2 At);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StationAiHeldComponent, WGAiFindActionEvent>(OnAction);
        SubscribeLocalEvent<WGAiAsleepComponent, ComponentStartup>(OnAsleep);
        Subs.BuiEvents<StationAiHeldComponent>(WGAiFindUiKey.Key, subs =>
        {
            subs.Event<WGAiFindMessage>(OnFind);
            subs.Event<WGAiGoToMessage>(OnGoTo);
            subs.Event<BoundUIClosedEvent>(OnClosed);
        });
    }

    private void OnAction(Entity<StationAiHeldComponent> ent, ref WGAiFindActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!_cfg.GetCVar(AiCockpitCVars.Find))
        {
            _popup.PopupCursor(Loc.GetString("wg-ai-find-off"), ent, PopupType.MediumCaution);
            return;
        }

        if (_stationAi.WGLooksFromCore(ent))
        {
            _popup.PopupCursor(Loc.GetString("wg-ai-find-no-ship"), ent, PopupType.MediumCaution);
            return;
        }

        if (!_ui.TryToggleUi(ent.Owner, WGAiFindUiKey.Key, ent.Owner))
            return;

        _ui.SetUiState(ent.Owner, WGAiFindUiKey.Key, new WGAiFindState(string.Empty, new List<WGAiFound>()));
    }

    /// <summary>An AI that falls asleep has nothing left to search.</summary>
    private void OnAsleep(Entity<WGAiAsleepComponent> ent, ref ComponentStartup args)
    {
        _ui.CloseUi(ent.Owner, WGAiFindUiKey.Key);
    }

    private void OnClosed(Entity<StationAiHeldComponent> ent, ref BoundUIClosedEvent args)
    {
        _searches.Remove(ent);
    }

    private void OnFind(Entity<StationAiHeldComponent> ent, ref WGAiFindMessage args)
    {
        if (args.Actor != ent.Owner || !_cfg.GetCVar(AiCockpitCVars.Find))
            return;

        if (!_searches.TryGetValue(ent, out var search))
            _searches[ent] = search = new Search();

        if (_timing.CurTime < search.Next)
            return;

        search.Next = _timing.CurTime + SearchInterval;
        var text = args.Text.Trim();
        if (text.Length > MaxText)
            text = text[..MaxText];

        search.Places = text.Length == 0 ? new List<Place>() : Find(ent, text);
        _ui.SetUiState(ent.Owner, WGAiFindUiKey.Key,
            new WGAiFindState(text, search.Places.Select(place => new WGAiFound(place.Kind, place.Name)).ToList()));
    }

    private void OnGoTo(Entity<StationAiHeldComponent> ent, ref WGAiGoToMessage args)
    {
        if (args.Actor != ent.Owner
            || !_cfg.GetCVar(AiCockpitCVars.Find)
            || !_searches.TryGetValue(ent, out var search)
            || args.Index < 0
            || args.Index >= search.Places.Count)
            return;

        if (!GoTo(ent, search.Places[args.Index]))
            _popup.PopupCursor(Loc.GetString("wg-ai-find-gone"), ent, PopupType.MediumCaution);
    }

    /// <summary>What on an AI's ship goes by a text: rooms first, then people a camera shows, then machines.</summary>
    public List<Place> Find(EntityUid ai, string text)
    {
        var found = new List<Place>();
        if (_stationAi.WGLooksFromCore(ai) || Transform(ai).GridUid is not { } ship)
            return found;

        if (TryComp<NavMapComponent>(ship, out var plan))
        {
            foreach (var beacon in plan.Beacons.Values)
            {
                if (Matches(beacon.Text, text))
                    found.Add(new Place(WGAiFoundKind.Room, beacon.Text, null, beacon.Position));
            }
        }

        // The name comes first, as asking the cameras costs more.
        var people = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (people.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid != ship || uid == ai)
                continue;

            var name = Identity.Name(uid, EntityManager, ai);
            if (Matches(name, text) && IsShown(ai, uid))
                found.Add(new Place(WGAiFoundKind.Person, name, uid, default));
        }

        foreach (var (uid, kind) in _sight.Reporting(ship))
        {
            var name = Name(uid);
            if (Matches(name, text) || Matches(Loc.GetString($"wg-ai-find-words-{kind.ToString().ToLowerInvariant()}"), text))
                found.Add(new Place(WGAiFoundKind.Machine, name, uid, default));
        }

        return found
            .OrderBy(place => place.Kind)
            .ThenBy(place => place.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(MaxFound)
            .ToList();
    }

    /// <summary>Moves an AI's view to something it found. False if that has gone out of sight, or the AI isn't looking round.</summary>
    public bool GoTo(EntityUid ai, Place place)
    {
        if (Transform(ai).GridUid is not { } ship)
            return false;

        var to = place.At;
        if (place.Target is { } target)
        {
            if (TerminatingOrDeleted(target)
                || Transform(target).GridUid != ship
                || place.Kind == WGAiFoundKind.Person && !IsShown(ai, target)
                || place.Kind == WGAiFoundKind.Machine && !_sight.Reports(target))
                return false;

            to = _transform.WithEntityId(Transform(target).Coordinates, ship).Position;
        }

        if (!_stationAi.TryGetCore(ai, out var core)
            || core.Comp is not { Remote: true, RemoteEntity: { } eye }
            || TerminatingOrDeleted(eye))
            return false;

        // A body camera feed would keep the view where it is.
        RemComp<RatOverwatchWatchingComponent>(ai);
        var from = Vector2.Transform(_transform.GetWorldPosition(eye), _transform.GetInvWorldMatrix(ship));
        _transform.SetCoordinates(eye, new EntityCoordinates(ship, to));
        if (TryComp<ActorComponent>(ai, out var actor))
            RaiseNetworkEvent(new WGAiTrailEvent(GetNetEntity(ship), from, to), actor.PlayerSession);
        return true;
    }

    /// <summary>Whether a camera shows an AI somebody who isn't cloaked or disguised. A shape doesn't count, as it has no name.</summary>
    private bool IsShown(EntityUid ai, EntityUid person)
    {
        if (_sight.IsKeptFrom(ai, person) || _alarms.IsHidden(person))
            return false;

        return _sight.IsShown(person) ?? Transform(person).GridUid is { } ship
            && TryComp<BroadphaseComponent>(ship, out var broadphase)
            && TryComp<MapGridComponent>(ship, out var grid)
            && _stationAi.WGSees(ai, (ship, broadphase, grid), _map.LocalToTile(ship, grid, Transform(person).Coordinates));
    }

    private static bool Matches(string name, string text) => name.Contains(text, StringComparison.CurrentCultureIgnoreCase);
}
