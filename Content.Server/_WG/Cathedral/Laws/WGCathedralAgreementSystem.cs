using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using Content.Server.Chat.Systems;
using Content.Server.Clock;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.NpcSquads;
using Content.Shared.Clock;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Returned;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>Raised by reference as somebody listens to a chest. Whoever knows better what is heard there sets <see cref="Heard"/>.</summary>
[ByRefEvent]
public record struct WGListenedEvent(EntityUid Chest)
{
    public string? Heard;
}

/// <summary>On a clock that has been stopped because it is on the Shard, and goes again once it isn't.</summary>
[RegisterComponent, Access(typeof(WGCathedralAgreementSystem))]
public sealed partial class WGStoppedClockComponent : Component;

/// <summary>On somebody who has left the Shard: the strokes on which they will find they had stopped walking.</summary>
[RegisterComponent, Access(typeof(WGCathedralAgreementSystem))]
public sealed partial class WGCathedralAfterComponent : Component
{
    [ViewVariables]
    public readonly List<TimeSpan> Strokes = new();
}

/// <summary>Small things that agree all over the Shard: stopped clocks, pulses, the answered word, and what follows people home.</summary>
public sealed partial class WGCathedralAgreementSystem : EntitySystem
{
    /// <summary>The Drift from which a visitor breathes with the world.</summary>
    private const float Pulse = 60f;

    /// <summary>Tiles from which the word is answered, and by how many.</summary>
    private const float Earshot = 9f;
    private const int Voices = 12;

    /// <summary>The breaths after they have left at which it comes back to somebody.</summary>
    private static readonly int[] Afterwards = { 8, 14, 23 };

    private static readonly Regex Word = new(@"\bcoda\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(2);

    [Dependency] private ClockSystem _clocks = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralHintSystem _hints = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralUncannySystem _uncanny = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGDissenterSystem _dissenters = default!;
    [Dependency] private WGSquadSystem _squads = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private readonly Dictionary<EntityUid, long> _named = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<WGListenedEvent>(OnListened);
        SubscribeLocalEvent<WGThrownAtRandomEvent>(OnThrown);
        SubscribeLocalEvent<WGCathedralLeftEvent>(OnLeft);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        Stop(now);
        Remember(now);
    }

    /// <summary>Every clock on the Shard that the song carries to shows the minute it sinks, or, while it is under, the minute it next comes up.</summary>
    private void Stop(TimeSpan now)
    {
        TimeSpan? at = null;
        var left = _world.TryGetWorld(out var world) ? _world.Due(world.Value.Comp) - now : TimeSpan.Zero;
        var clocks = EntityQueryEnumerator<ClockComponent, TransformComponent>();
        while (clocks.MoveNext(out var uid, out var clock, out var xform))
        {
            var stopped = HasComp<WGStoppedClockComponent>(uid);
            if (!_world.OnWorld(xform.MapUid) || _quiet.IsQuiet(uid))
            {
                if (!stopped)
                    continue;

                RemComp<WGStoppedClockComponent>(uid);
                _clocks.WGStop((uid, clock), null);
                continue;
            }

            // One that was broken before it came here is left as it is.
            if (!stopped)
            {
                if (clock.StuckTime != null)
                    continue;

                AddComp<WGStoppedClockComponent>(uid);
            }

            if (at == null)
            {
                _clocks.WGStop((uid, clock), null);
                var minute = _clocks.GetClockTime((uid, clock)) + (left > TimeSpan.Zero ? left : TimeSpan.Zero);
                at = TimeSpan.FromMinutes(Math.Round(minute.TotalMinutes));
            }

            _clocks.WGStop((uid, clock), at);
        }
    }

    /// <summary>Whoever is thrown somewhere at random up there is straight across the world, each time.</summary>
    private void OnThrown(ref WGThrownAtRandomEvent args)
    {
        if (!TryComp(args.Who, out TransformComponent? xform) || xform.MapUid is not { } map || !_world.TryGetGround(out var ground)
            || !TryComp<WGCathedralLayerComponent>(ground, out var layer) || layer.Still || _quiet.IsQuiet(args.Who))
            return;

        var across = layer.Centre * 2f - _transform.GetWorldPosition(xform);
        if (map == ground.Value.Owner)
        {
            args.To = _squads.Footing(map, across);
            return;
        }

        // In the crypts it has to be a passage, not a room that is walled up.
        if (map != ground.Value.Comp.Below || ground.Value.Comp.Plan is not { } plan)
            return;

        var best = float.MaxValue;
        foreach (var (tile, cell) in plan.Crypts)
        {
            var at = ground.Value.Comp.Origin + tile + new Vector2(0.5f, 0.5f);
            if (cell is not (WGCathedralCell.Passage or WGCathedralCell.Round) || (at - across).LengthSquared() >= best)
                continue;

            best = (at - across).LengthSquared();
            args.To = new EntityCoordinates(map, at);
        }

        if (args.To is { } to)
            args.To = _squads.Footing(map, to.Position);
    }

    private void OnListened(ref WGListenedEvent args)
    {
        if (!_world.OnWorld(Transform(args.Chest).MapUid) || _quiet.IsQuiet(args.Chest))
            return;

        if (HasComp<WGPilgrimComponent>(args.Chest) || TryComp<WGDriftComponent>(args.Chest, out var drift) && drift.Mind >= Pulse)
            args.Heard = Loc.GetString("wg-cathedral-pulse");
    }

    /// <summary>Somebody has said the word aloud. All in earshot who belong there answer to it, in one voice, once in a breath.</summary>
    private void OnSpoke(EntitySpokeEvent args)
    {
        var map = Transform(args.Source).MapUid;
        if (args.IsWhisper || args.Channel != null || !args.IsVoiced() || _world.Belongs(args.Source) || !Word.IsMatch(args.Message) || !Whole(args.Source)
            || _feasts.On?.Mute == true || _quiet.IsQuiet(args.Source))
            return;

        _hints.Tell(args.Source, WGCathedralHint.Word);
        var breath = WGCathedralBreath.Count(_timing.CurTime);
        if (_named.TryGetValue(args.Source, out var last) && last == breath)
            return;

        _named[args.Source] = breath;
        var at = _transform.GetWorldPosition(args.Source);
        var near = new List<(float Distance, EntityUid Who)>();
        var pilgrims = EntityQueryEnumerator<WGPilgrimComponent, TransformComponent>();
        while (pilgrims.MoveNext(out var uid, out _, out var xform))
        {
            var distance = (_transform.GetWorldPosition(xform) - at).Length();
            if (xform.MapUid == map && distance <= Earshot && _mobs.IsAlive(uid) && !_dissenters.IsAwake(uid)
                && (!HasComp<ActorComponent>(uid) || CompOrNull<WGKeepsTimeComponent>(uid)?.On == true))
                near.Add((distance, uid));
        }

        if (near.Count == 0)
            return;

        // It is always answered. But it was the one thing for them in this breath.
        _uncanny.Spend(args.Source);
        foreach (var (_, who) in near.OrderBy(one => one.Distance).Take(Voices))
        {
            // They stop and turn round for it. On the stroke nobody says anything until it is over.
            _table.StopFor(who, args.Source, _timing.CurTime);
            _table.SaySoon(who, Loc.GetString("wg-cathedral-word-here"), _timing.CurTime, 0);
            // It is said for a player who keeps time with the others.
            if (HasComp<ActorComponent>(who))
                _popup.PopupEntity(Loc.GetString("wg-cathedral-word-with-them"), who, who);
        }
    }

    /// <summary>Whether the word is in what somebody said.</summary>
    public static bool HasWord(string message) => Word.IsMatch(message);

    /// <summary>Whether the word comes out whole where somebody is: on the Shard, but not under it, and by its gate.</summary>
    public bool Whole(EntityUid speaker)
    {
        return TryComp<WGCathedralLayerComponent>(Transform(speaker).MapUid, out var layer) ? layer is { Under: false, Still: false } : _world.ByGate(speaker);
    }

    private void OnLeft(ref WGCathedralLeftEvent args)
    {
        if (!_players.TryGetSessionById(args.User, out var session) || session.AttachedEntity is not { } mob || !_mobs.IsAlive(mob) || _world.Belongs(mob))
            return;

        var strokes = EnsureComp<WGCathedralAfterComponent>(mob).Strokes;
        strokes.Clear();
        foreach (var breath in Afterwards)
        {
            strokes.Add(WGCathedralBreath.NextStroke(_timing.CurTime + TimeSpan.FromSeconds(breath * WGCathedralBreath.Length)));
        }
    }

    /// <summary>Three times, on a stroke, somebody who has left finds that they had stopped walking. It is only text.</summary>
    private void Remember(TimeSpan now)
    {
        var all = EntityQueryEnumerator<WGCathedralAfterComponent>();
        while (all.MoveNext(out var uid, out var after))
        {
            if (after.Strokes.Count == 0)
            {
                RemCompDeferred<WGCathedralAfterComponent>(uid);
                continue;
            }

            if (now < after.Strokes[0])
                continue;

            after.Strokes.RemoveAt(0);
            if (_mobs.IsAlive(uid) && !_world.OnWorld(Transform(uid).MapUid))
                _popup.PopupEntity(Loc.GetString("wg-cathedral-after"), uid, uid);
        }
    }
}
