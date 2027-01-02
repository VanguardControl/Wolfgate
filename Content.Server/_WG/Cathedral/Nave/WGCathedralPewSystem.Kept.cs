using System.Numerics;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Lattice;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.Cuffs.Components;
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Nave;

/// <summary>The seat that is kept for you: at the aisle end of a row, with a name on it, and nobody is ever in it.</summary>
public sealed partial class WGCathedralPewSystem
{
    /// <summary>How long somebody sits there before the song asks, and between two times it does.</summary>
    private static readonly TimeSpan AsksAfter = TimeSpan.FromSeconds(15), AsksAgain = TimeSpan.FromSeconds(WGCathedralBreath.Length);

    /// <summary>The Drift from which nothing is missing any more, and nobody waits for them to come in.</summary>
    private const float Whole = 90f;

    /// <summary>Tiles from which one of those in the pews lets somebody know that it is their turn.</summary>
    private const float Prompts = 9f;

    private readonly HashSet<EntityUid> _here = new();
    private TimeSpan _nextKept;

    private void InitializeKept()
    {
        SubscribeLocalEvent<WGKeptSeatComponent, ExaminedEvent>(OnKeptExamined);
        SubscribeLocalEvent<WGKeptSeatComponent, StrapAttemptEvent>((Entity<WGKeptSeatComponent> ent, ref StrapAttemptEvent args) => _put = (ent, args.Buckle, args.User));
        SubscribeLocalEvent<WGKeptSeatComponent, StrappedEvent>(OnKeptStrapped);
        SubscribeLocalEvent<WGKeptSeatComponent, UnstrappedEvent>((Entity<WGKeptSeatComponent> ent, ref UnstrappedEvent _) => ent.Comp.Sits = null);
    }

    /// <summary>Whether somebody sits in the seat that is kept for them. For as long as they do nobody on the world wonders about them.</summary>
    public bool Sits(EntityUid mob)
    {
        return TryComp<BuckleComponent>(mob, out var buckle) && TryComp<WGKeptSeatComponent>(buckle.BuckledTo, out var seat) && seat.Sits == mob;
    }

    /// <summary>Where the seat is that is kept for somebody while they are in the nave.</summary>
    public bool TryGetKeptSeat(EntityUid mob, out Vector2 at)
    {
        at = default;
        if (!_here.Contains(mob) || !TryGet(out var nave))
            return false;

        foreach (var uid in nave.Value.Comp.Kept)
        {
            if (CompOrNull<WGKeptSeatComponent>(uid)?.For != mob)
                continue;

            at = _transform.GetWorldPosition(uid);
            return true;
        }

        return false;
    }

    private void UpdateKept(TimeSpan now)
    {
        if (now < _nextKept || !TryGet(out var nave) || !TryComp<WGCathedralLayerComponent>(nave, out var layer))
            return;

        _nextKept = now + TimeSpan.FromSeconds(1);
        _here.Clear();
        foreach (var (session, mob) in _world.Visitors())
        {
            var xform = Transform(mob);
            if (xform.MapUid != nave.Value.Owner || HasComp<GhostComponent>(mob) || _mobs.IsDead(mob) || _world.Belongs(mob)
                || !WGCathedralNave.Contains(_transform.GetWorldPosition(xform) - layer.Centre) || _quiet.IsQuiet(mob))
                continue;

            _here.Add(mob);
            Listen(mob, now);
            Prompt(mob, now);
            KeepFor(nave.Value, mob);
        }

        var others = EntityQueryEnumerator<WGNaveVisitorComponent>();
        while (others.MoveNext(out var uid, out _))
        {
            if (!_here.Contains(uid))
                RemCompDeferred<WGNaveVisitorComponent>(uid);
        }

        foreach (var uid in nave.Value.Comp.Kept)
        {
            if (!TryComp<WGKeptSeatComponent>(uid, out var seat))
                continue;

            if (seat.For is { } kept && !HasComp<WGCathedralVisitorComponent>(kept))
                seat.For = null;

            if (seat.Sits is { } sits)
                Ask(seat, sits, now);
        }
    }

    /// <summary>Lets everyone know which part somebody in the nave has, so that all see the heads turn to them, and gives them the button for it.</summary>
    private void Listen(EntityUid mob, TimeSpan now)
    {
        if (CompOrNull<WGCathedralPlaceComponent>(mob)?.Part is not { } part)
            return;

        // They may have been in here a moment ago, and have come in with their part then.
        if (!EnsureComp<WGNaveVisitorComponent>(mob, out var visitor))
            visitor.Hummed = CompOrNull<WGCathedralVisitorComponent>(mob)?.Hummed ?? -1;

        var whole = (CompOrNull<WGDriftComponent>(mob)?.Mind ?? 0f) >= Whole;
        if (visitor.Part != part || visitor.Whole != whole)
        {
            visitor.Part = part;
            visitor.Whole = whole;
            Dirty(mob, visitor);
        }

        Ready((mob, visitor), now);
    }

    /// <summary>The first time that the tune comes to somebody's part, whoever sits nearest lets them know.</summary>
    private void Prompt(EntityUid mob, TimeSpan now)
    {
        if (!TryComp<WGNaveVisitorComponent>(mob, out var visitor) || visitor.Whole || WGCathedralBreath.Turn(now) != visitor.Part
            || _feasts.On?.Mute == true || _hints.Knows(mob, WGCathedralHint.Part))
            return;

        EntityUid? nearest = null;
        var best = Prompts;
        var at = _transform.GetWorldPosition(mob);
        var sitting = EntityQueryEnumerator<WGCathedralCongregantComponent, TransformComponent>();
        while (sitting.MoveNext(out var uid, out _, out var xform))
        {
            var distance = (_transform.GetWorldPosition(xform) - at).Length();
            if (xform.MapUid != Transform(mob).MapUid || distance >= best)
                continue;

            best = distance;
            nearest = uid;
        }

        if (nearest is not { } sleeper)
            return;

        _hints.Learn(mob, WGCathedralHint.Part);
        var text = Loc.GetString("wg-cathedral-hint-part");
        // Further off a whisper comes in pieces.
        if (best <= ChatSystem.WhisperClearRange)
            _chat.TrySendInGameICMessage(sleeper, text, InGameICChatType.Whisper, false, ignoreActionBlocker: true);
        else
            _popup.PopupEntity(text, sleeper, mob, PopupType.Medium);
    }

    /// <summary>Finds somebody the nearest seat that isn't kept for another who is here.</summary>
    private void KeepFor(Entity<WGCathedralNaveComponent> nave, EntityUid mob)
    {
        var at = _transform.GetWorldPosition(mob);
        WGKeptSeatComponent? best = null;
        var nearest = float.MaxValue;
        foreach (var uid in nave.Comp.Kept)
        {
            if (!TryComp<WGKeptSeatComponent>(uid, out var seat))
                continue;

            if (seat.For == mob)
                return;

            var distance = (_transform.GetWorldPosition(uid) - at).LengthSquared();
            if (seat.For != null || seat.Sits != null || distance >= nearest)
                continue;

            nearest = distance;
            best = seat;
        }

        if (best != null)
            best.For = mob;
    }

    private void OnKeptStrapped(Entity<WGKeptSeatComponent> ent, ref StrappedEvent args)
    {
        var mob = args.Buckle.Owner;
        if (!HasComp<WGCathedralVisitorComponent>(mob))
            return;

        // The seat somebody sits down in was always theirs.
        if (TryGet(out var nave))
        {
            foreach (var uid in nave.Value.Comp.Kept)
            {
                if (TryComp<WGKeptSeatComponent>(uid, out var other) && other.For == mob)
                    other.For = null;
            }
        }

        ent.Comp.For = ent.Comp.Sits = mob;
        ent.Comp.Since = _timing.CurTime;
        ent.Comp.Asks = _timing.CurTime + AsksAfter;
        ent.Comp.Willing = _put.Seat == ent.Owner && _put.Sits == mob && (_put.By == null || _put.By == mob);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-kept-sit"), mob, mob, PopupType.Medium);
    }

    /// <summary>The song asks only those who sat down by themselves and are free to get up, and never while it still waits for an answer.</summary>
    private void Ask(WGKeptSeatComponent seat, EntityUid mob, TimeSpan now)
    {
        if (!seat.Willing || now < seat.Asks || !_mobs.IsAlive(mob) || _world.IsChoir(mob) || HasComp<WGChoirOfferComponent>(mob)
            || TryComp<CuffableComponent>(mob, out var cuffs) && !cuffs.CanStillInteract || !TryComp<ActorComponent>(mob, out var actor))
            return;

        seat.Asks = now + AsksAgain;
        _choir.Offer(actor.PlayerSession, mob);
    }

    private void OnKeptExamined(Entity<WGKeptSeatComponent> ent, ref ExaminedEvent args)
    {
        var name = CompOrNull<WGCathedralVisitorComponent>(ent.Comp.For)?.Kept;
        args.PushMarkup(string.IsNullOrEmpty(name) ? Loc.GetString("wg-cathedral-pew-plate-blank") : Loc.GetString("wg-cathedral-kept-plate", ("name", FormattedMessage.EscapeText(name))));
    }
}
