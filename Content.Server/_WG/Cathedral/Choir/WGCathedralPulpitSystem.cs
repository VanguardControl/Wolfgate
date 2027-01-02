using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Procession;
using Content.Server._WG.Cathedral.World;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Server.Popups;
using Content.Shared._WG.Cathedral.Choir;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Database;
using Content.Shared.Mobs.Systems;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Choir;

/// <summary>The church's pulpit: what is known there, and who preaches from it.</summary>
[RegisterComponent, Access(typeof(WGCathedralPulpitSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralPulpitComponent : Component
{
    /// <summary>When the squads can next be sent.</summary>
    [ViewVariables]
    public TimeSpan Next;

    /// <summary>When everybody can next be called in.</summary>
    [ViewVariables]
    public TimeSpan NextCall;

    /// <summary>Who preaches, until when, how many lines they have left and when the next may be.</summary>
    [ViewVariables]
    public EntityUid? Preacher;

    [ViewVariables]
    public TimeSpan Until, NextLine;

    [ViewVariables]
    public int Lines;

    /// <summary>The rising there was last a sermon in.</summary>
    [ViewVariables]
    public int Preached;
}

/// <summary>The pulpit's window: read what the world knows, send the beadles somewhere, and speak to the sector once a rising.</summary>
public sealed partial class WGCathedralPulpitSystem : EntitySystem
{
    /// <summary>Places something was heard at that the pulpit shows, and the lines a sermon can have.</summary>
    private const int Noises = 5, SermonLines = 20;

    /// <summary>Tiles from the pulpit within which somebody preaches from it.</summary>
    private const float AtIt = 2.5f;

    /// <summary>Tiles from the middle of a chapel, or from the church's, within which something was near it.</summary>
    private const float Close = 60f;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1), BetweenOrders = TimeSpan.FromSeconds(60), BetweenLines = TimeSpan.FromSeconds(3);

    /// <summary>How long everybody stays in once they are called, and how long after that they can't be called again.</summary>
    public static readonly TimeSpan CalledFor = TimeSpan.FromMinutes(5), BetweenCalls = TimeSpan.FromMinutes(10);

    /// <summary>How long a sermon lasts.</summary>
    public static readonly TimeSpan SermonLength = TimeSpan.FromSeconds(60);

    private static readonly Color SermonColour = Color.FromHex("#b9a8f4");
    private static readonly SoundSpecifier SermonSound = new SoundPathSpecifier("/Audio/_WG/Fragments/seeing.ogg", AudioParams.Default.WithVolume(-4f));

    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralPewSystem _pews = default!;
    [Dependency] private WGCathedralProcessionSystem _procession = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralPulpitComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<WGCathedralPulpitComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<WGCathedralPulpitComponent, WGPulpitSendMessage>(OnSend);
        SubscribeLocalEvent<WGCathedralPulpitComponent, WGPulpitCallInMessage>(OnCallIn);
        SubscribeLocalEvent<WGCathedralPulpitComponent, WGPulpitPreachMessage>(OnPreach);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var pulpits = EntityQueryEnumerator<WGCathedralPulpitComponent>();
        while (pulpits.MoveNext(out var uid, out var pulpit))
        {
            if (pulpit.Preacher is { } preacher && (now >= pulpit.Until || !IsAt((uid, pulpit), preacher)))
                EndSermon((uid, pulpit));

            if (_ui.IsUiOpen(uid, WGCathedralPulpitUiKey.Key))
                Show((uid, pulpit));
        }
    }

    private void OnOpenAttempt(Entity<WGCathedralPulpitComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (args.Cancelled || _world.IsChoir(args.User))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-cathedral-pulpit-nothing"), ent, args.User);
    }

    private void OnOpened(Entity<WGCathedralPulpitComponent> ent, ref BoundUIOpenedEvent args)
    {
        Show(ent);
    }

    /// <summary>What is known there. It is what the world has been told, so no visitor is on it.</summary>
    private void Show(Entity<WGCathedralPulpitComponent> ent)
    {
        var now = _timing.CurTime;
        var chapels = new List<WGPulpitChapel>();
        var noises = new List<WGPulpitNoise>();
        if (_chapels.TryGet(out var ground, out var all))
        {
            foreach (var chapel in all.Chapels)
            {
                var state = chapel.State == WGChapelState.Broken ? WGPulpitChapelState.Broken : _chapels.Turned(chapel.Kind) ? WGPulpitChapelState.Turned : WGPulpitChapelState.Stands;
                chapels.Add(new WGPulpitChapel(chapel.Kind, state, chapel.Parts.Count(part => part.State == WGPartState.Whole), chapel.Parts.Count));
            }

            var centre = Comp<WGCathedralLayerComponent>(ground).Centre;
            foreach (var (at, amount) in _garrison.Heard(Noises))
            {
                var near = all.Chapels.MinBy(chapel => (chapel.Centre.Position - at).Length());
                if ((at - centre).Length() <= Close || near == null)
                    noises.Add(new WGPulpitNoise(null, amount));
                else
                    noises.Add(new WGPulpitNoise(near.Kind, amount));
            }
        }

        var (beadles, mustered) = _garrison.Strength();
        var (seated, seats) = _pews.TryGet(out var nave) ? (nave.Value.Comp.Count, nave.Value.Comp.Seats.Count) : (0, 0);
        _ui.SetUiState(ent.Owner, WGCathedralPulpitUiKey.Key, new WGCathedralPulpitState(chapels, beadles, mustered, seated, seats, noises,
            ent.Comp.Next, ent.Comp.Preacher == null ? null : ent.Comp.Until, !MayPreach(ent),
            _table.TryGetTable(out var table) && _table.CalledIn(table.Value) ? table.Value.Comp.CalledIn : null, ent.Comp.NextCall));
    }

    private void OnSend(Entity<WGCathedralPulpitComponent> ent, ref WGPulpitSendMessage args)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.Next || !_world.IsChoir(args.Actor) || !_chapels.TryGet(out var ground, out var all))
            return;

        var to = Comp<WGCathedralLayerComponent>(ground).Centre;
        if (args.To is { } kind)
        {
            if (all.Chapels.Find(chapel => chapel.Kind == kind) is not { } chapel)
                return;

            to = chapel.Centre.Position;
        }

        var sent = args.Search ? _garrison.Search(to) : _garrison.SendAll(to);
        _popup.PopupEntity(Loc.GetString(args.Search ? "wg-cathedral-pulpit-searches" : "wg-cathedral-pulpit-sent", ("count", sent)), ent, args.Actor);
        if (sent == 0)
            return;

        ent.Comp.Next = now + BetweenOrders;
        _log.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(args.Actor):player} sent {sent} squads of beadles to {(args.Search ? "search " : "")}{args.To?.ToString() ?? "the church"} from the pulpit");
        Show(ent);
    }

    /// <summary>Has everybody go home, or lets them out again before their time.</summary>
    private void OnCallIn(Entity<WGCathedralPulpitComponent> ent, ref WGPulpitCallInMessage args)
    {
        CallIn(ent, args.Actor);
    }

    /// <summary>Has one of the Choir call the Shard's people in, or let them out if they are in. Whether they did.</summary>
    public bool CallIn(Entity<WGCathedralPulpitComponent> ent, EntityUid by)
    {
        var now = _timing.CurTime;
        if (!_world.IsChoir(by) || !IsAt(ent, by) || !_table.TryGetTable(out var table))
            return false;

        var isIn = _table.CalledIn(table.Value);
        if (!isIn && now < ent.Comp.NextCall)
            return false;

        _table.CallIn(table.Value, isIn ? now : now + CalledFor);
        ent.Comp.NextCall = (isIn ? now : now + CalledFor) + BetweenCalls;
        _popup.PopupEntity(Loc.GetString(isIn ? "wg-cathedral-pulpit-let-out" : "wg-cathedral-pulpit-called-in"), ent, by);
        _log.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(by):player} {(isIn ? "let the Shard's people out again" : "called the Shard's people in")} from the pulpit");
        Show(ent);
        return true;
    }

    /// <summary>Whether there can be a sermon: once in each rising, while the world is up.</summary>
    private bool MayPreach(Entity<WGCathedralPulpitComponent> ent)
    {
        return _world.TryGetWorld(out var world) && world.Value.Comp.Phase is WGCathedralPhase.Up or WGCathedralPhase.Sinking && ent.Comp.Preached != world.Value.Comp.Rises;
    }

    private void OnPreach(Entity<WGCathedralPulpitComponent> ent, ref WGPulpitPreachMessage args)
    {
        Preach(ent, args.Actor);
    }

    /// <summary>Has one of the Choir begin the sermon: what they say there is heard in the whole sector for a minute.</summary>
    public bool Preach(Entity<WGCathedralPulpitComponent> ent, EntityUid by)
    {
        if (!_world.IsChoir(by) || !IsAt(ent, by) || !MayPreach(ent) || !_world.TryGetWorld(out var world))
            return false;

        ent.Comp.Preached = world.Value.Comp.Rises;
        ent.Comp.Preacher = by;
        ent.Comp.Until = _timing.CurTime + SermonLength;
        ent.Comp.NextLine = TimeSpan.Zero;
        ent.Comp.Lines = SermonLines;
        // Whoever walks with the Sultan's hymn hears it as well, and goes home.
        _procession.CallBack();
        _chat.DispatchGlobalAnnouncement(Loc.GetString("wg-cathedral-sermon-begins"), Loc.GetString("wg-cathedral-sermon-sender"), true, SermonSound, SermonColour);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-pulpit-speak"), ent, by);
        _log.Add(LogType.Chat, LogImpact.High, $"{ToPrettyString(by):player} began a sermon to the whole sector from the Shard's pulpit");
        Show(ent);
        return true;
    }

    private bool IsAt(Entity<WGCathedralPulpitComponent> ent, EntityUid mob)
    {
        return !TerminatingOrDeleted(mob) && _mobs.IsAlive(mob)
            && Transform(mob).Coordinates.TryDistance(EntityManager, _transform, Transform(ent).Coordinates, out var distance) && distance <= AtIt;
    }

    private void EndSermon(Entity<WGCathedralPulpitComponent> ent)
    {
        if (ent.Comp.Preacher is { } preacher && !TerminatingOrDeleted(preacher))
            _popup.PopupEntity(Loc.GetString("wg-cathedral-pulpit-over"), preacher, preacher);
        ent.Comp.Preacher = null;
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        if (args.IsWhisper || args.Channel != null || string.IsNullOrWhiteSpace(args.Message))
            return;

        var now = _timing.CurTime;
        var pulpits = EntityQueryEnumerator<WGCathedralPulpitComponent>();
        while (pulpits.MoveNext(out var uid, out var pulpit))
        {
            if (pulpit.Preacher != args.Source || now >= pulpit.Until || pulpit.Lines <= 0 || !IsAt((uid, pulpit), args.Source))
                continue;

            if (now < pulpit.NextLine)
            {
                _popup.PopupEntity(Loc.GetString("wg-cathedral-pulpit-soon", ("seconds", (int) Math.Ceiling((pulpit.NextLine - now).TotalSeconds))), uid, args.Source);
                continue;
            }

            pulpit.Lines--;
            pulpit.NextLine = now + BetweenLines;
            _chat.DispatchGlobalAnnouncement(args.Message, Loc.GetString("wg-cathedral-sermon-sender"), false, null, SermonColour);
        }
    }
}
