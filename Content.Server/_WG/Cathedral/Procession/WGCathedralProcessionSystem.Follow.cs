using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.People;
using Content.Server.NPC.HTN;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Mobs;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared._WG.BankLedger;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;
using StationMember = Content.Shared.Station.Components.StationMemberComponent;

namespace Content.Server._WG.Cathedral.Procession;

/// <summary>Those who follow: in twos over the ground that was just walked, onto a ship if it comes to that, and off the Shard for good.</summary>
public sealed partial class WGCathedralProcessionSystem
{
    /// <summary>Places of the way that are remembered, and tiles between two of them.</summary>
    private const int Remembered = 60;
    private const float Apart = 1f;

    /// <summary>Tiles from one pair to the next, and from the middle to each of the two.</summary>
    private const float Between = 1.6f, Aside = 0.7f;

    /// <summary>Top walking speed in tiles a second, and the tiles from their place at which they need a path and at which they are lost.</summary>
    private const float Fastest = 3.4f, Strayed = 6f, Close = 3f, LostAt = 45f;

    /// <summary>Tiles they go along the way at a time, if they are on it and their place is farther off.</summary>
    private const float Along = 2f;

    /// <summary>Tiles from their seat at which they sit down in it.</summary>
    private const float AtSeat = 1.1f;

    /// <summary>Tiles from a station's edge at which somebody has come to it.</summary>
    private const float AtStation = 40f;

    /// <summary>Tiles from somebody who was brought home at which a player can be thanked for it.</summary>
    private const float PaidWithin = 30f;

    /// <summary>Ticks between two looks for a door in front of one of them.</summary>
    private const uint DoorEvery = 8;

    /// <summary>What each who is brought off is worth, and to whom.</summary>
    public const int Worth = 2000;
    private const string Thankful = "WGContractorPDVQuartermaster";

    private static readonly Color Gold = Color.FromHex("#d4a83a");

    /// <summary>How long before they kneel, how long they search, how long they take to sit, and how long they stay about a station.</summary>
    private static readonly TimeSpan KneelAfter = TimeSpan.FromSeconds(3), SeekFor = TimeSpan.FromSeconds(30), SitWithin = TimeSpan.FromSeconds(60),
        StayFor = TimeSpan.FromMinutes(5);

    /// <summary>The way from whoever leads back over the ground, for this tick.</summary>
    private readonly List<Vector2> _way = new();

    /// <summary>Has one of those who walk the roads leave their line and follow. Nobody walks in their place.</summary>
    private void Follow(Entity<WGProcessionComponent> source, Entity<WGTimetableWalkerComponent> walker)
    {
        _table.Guide(walker, true);
        _table.SetEyes(walker, true);
        Join(source, walker, null, null);
    }

    /// <summary>Has one of those in the pews get up. Nobody sits there after them.</summary>
    private void Rise(Entity<WGCathedralNaveComponent> nave, Entity<WGCathedralPewComponent> seat, Entity<WGProcessionComponent> source)
    {
        if (seat.Comp.Sitter is not { } sitter || !_table.TryGetTable(out var ground))
            return;

        _pews.Clear(nave, seat);
        _faces.Count(source.Comp.By, WGFaceTally.Pew);
        var body = _table.MakePilgrim(ground.Value, unchecked((int) seat.Owner.GetHashCode() * 31 + sitter.Name.Length), Transform(seat).Coordinates,
            number: CompOrNull<WGFolkComponent>(seat)?.Number);
        _pews.Up(seat, body, WGFolkAs.Body);
        // On the road they have no names. In here each has a plate.
        _meta.SetEntityName(body, sitter.Name);
        if (TryComp<HTNComponent>(body, out var htn))
            _htn.SetHTNEnabled((body, htn), false);
        _table.SetEyes(body, true);
        Join(source, body, seat, sitter);
        if (_random.Prob(Speaks))
            _table.Say(body, Loc.GetString($"wg-cathedral-follow-{_random.Next(Lines) + 1}"));
    }

    private void Join(Entity<WGProcessionComponent> source, EntityUid body, EntityUid? seat, WGPewSitter? sitter)
    {
        var follows = EnsureComp<WGFollowsHerComponent>(body);
        follows.Source = source;
        follows.Seat = seat;
        follows.Sitter = sitter;
        source.Comp.Followers.Add(body);
        Log.Debug($"{ToPrettyString(body)} follows {ToPrettyString(source)}, the {source.Comp.Followers.Count}. of them.");
    }

    /// <summary>One of them goes back to where they came from: to their place on the road, or to their seat.</summary>
    private void TurnBack(Entity<WGFollowsHerComponent> ent)
    {
        if (ent.Comp.Off || ent.Comp.SitsBy != null)
            return;

        Leave(ent);
        Stand(ent);
        _table.Pose(ent, false);
        if (ent.Comp.Seat is { } seat && !TerminatingOrDeleted(seat))
        {
            ent.Comp.SitsBy = _timing.CurTime + SitWithin;
            _steering.Register(ent, Transform(seat).Coordinates);
            return;
        }

        _steering.Unregister(ent);
        if (TryComp<WGTimetableWalkerComponent>(ent, out var walker))
            _table.Guide((ent, walker), false);
        else if (TryComp<HTNComponent>(ent, out var htn))
            _htn.SetHTNEnabled((ent, htn), true);
        RemComp<WGFollowsHerComponent>(ent);
    }

    private void Leave(Entity<WGFollowsHerComponent> ent)
    {
        if (TryComp<WGProcessionComponent>(ent.Comp.Source, out var source))
            source.Followers.Remove(ent);
    }

    private void OnFollowerGone(Entity<WGFollowsHerComponent> ent, ref ComponentShutdown args)
    {
        Leave(ent);
    }

    private void OnFollowerState(Entity<WGFollowsHerComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive)
            return;

        Stand(ent);
        _steering.Unregister(ent);
        RemCompDeferred<WGFollowsHerComponent>(ent);
    }

    /// <summary>Remembers the way whoever leads has come.</summary>
    private void Track(Hymn hymn, TimeSpan now)
    {
        var trail = hymn.Source.Comp.Trail;
        var at = Transform(hymn.Leads).Coordinates;
        if (trail.Count > 0)
        {
            var last = trail[^1].IsValid(EntityManager) ? _transform.ToMapCoordinates(trail[^1]) : MapCoordinates.Nullspace;
            if (last.MapId != hymn.At.MapId || (last.Position - hymn.At.Position).Length() > Apart * 8f)
                trail.Clear();
            else if ((last.Position - hymn.At.Position).Length() < Apart)
                return;
        }

        trail.Add(at);
        hymn.Source.Comp.Moved = now;
        if (trail.Count > Remembered)
            trail.RemoveAt(0);
    }

    /// <summary>Walks each of them to their place behind it.</summary>
    private void Walk(Hymn hymn, TimeSpan now)
    {
        var comp = hymn.Source.Comp;
        if (comp.Followers.Count == 0)
            return;

        // Behind somebody who has gone aboard of a ship they crowd in as far as the way goes in there.
        var grid = Transform(hymn.Leads).GridUid;
        var aboard = grid != null && grid != Transform(hymn.Leads).MapUid;
        var (deck, inside) = (0f, aboard);
        _way.Clear();
        _way.Add(hymn.At.Position);
        for (var i = comp.Trail.Count - 1; i >= 0; i--)
        {
            var spot = comp.Trail[i];
            if (!spot.IsValid(EntityManager))
                continue;

            var at = _transform.ToMapCoordinates(spot).Position;
            var length = (at - _way[^1]).Length();
            if (length < 0.05f)
                continue;

            inside &= spot.EntityId == grid;
            if (inside)
                deck += length;
            _way.Add(at);
        }

        // They kneel to the icon, and not to anybody.
        var stopped = hymn.Range > 0f && now - comp.Moved > KneelAfter;
        for (var i = 0; i < comp.Followers.Count; i++)
        {
            var uid = comp.Followers[i];
            if (!TryComp<WGFollowsHerComponent>(uid, out var follows) || !TryComp<InputMoverComponent>(uid, out var mover))
                continue;

            var xform = Transform(uid);
            if (xform.MapID != hymn.At.MapId)
                continue;

            var back = Between * (i / 2 + 1);
            if (aboard)
                back = Math.Min(back, Math.Max(deck - 0.4f, 0.8f));
            var aside = (i & 1) == 0 ? Aside : -Aside;
            var place = Place(back, aside);
            var at = _transform.GetWorldPosition(xform);
            if ((place - at).Length() > LostAt)
            {
                TurnBack((uid, follows));
                continue;
            }

            // Whoever is on the way but not at their place goes along it, and not through what it goes round.
            if ((place - at).Length() > Close && Nearest(at) is var (along, off) && off < Close)
                place = Place(along + Math.Clamp(back - along, -Along, Along), aside);
            Step((uid, follows), mover, xform, place, hymn, stopped, now);
        }
    }

    /// <summary>The place so many tiles back along the way, and to one side of it. Where nobody has walked they keep on in line.</summary>
    private Vector2 Place(float back, float aside)
    {
        var way = _way.Count > 1 ? Vector2.Normalize(_way[1] - _way[0]) : -Vector2.UnitY;
        for (var i = 1; i < _way.Count; i++)
        {
            var step = _way[i] - _way[i - 1];
            var length = step.Length();
            way = step / length;
            if (back <= length)
                return _way[i - 1] + way * back + new Vector2(way.Y, -way.X) * aside;

            back -= length;
        }

        return _way[^1] + way * back + new Vector2(way.Y, -way.X) * aside;
    }

    /// <summary>How far back along the way it comes nearest to a point, and how near.</summary>
    private (float Along, float Off) Nearest(Vector2 at)
    {
        var (along, off, gone) = (0f, (at - _way[0]).Length(), 0f);
        for (var i = 1; i < _way.Count; i++)
        {
            var step = _way[i] - _way[i - 1];
            var length = step.Length();
            var share = Math.Clamp(Vector2.Dot(at - _way[i - 1], step) / (length * length), 0f, 1f);
            var here = (at - _way[i - 1] - step * share).Length();
            if (here < off)
                (along, off) = (gone + length * share, here);

            gone += length;
        }

        return (along, off);
    }

    private void Step(Entity<WGFollowsHerComponent> ent, InputMoverComponent mover, TransformComponent xform, Vector2 place, Hymn hymn, bool stopped, TimeSpan now)
    {
        var at = _transform.GetWorldPosition(xform);
        var off = place - at;
        var distance = off.Length();
        if (ent.Comp.Astray is { } since && now - since > SeekFor)
        {
            TurnBack(ent);
            return;
        }

        // Too far off to walk there straight: they look for a way, and are walked again from where the others are.
        if (ent.Comp.Seeks ? distance > Close : distance > Strayed)
        {
            ent.Comp.Astray ??= now;
            _table.Pose(ent, false);
            Stand(ent);
            ent.Comp.Seeks = true;
            _steering.Register(ent, new EntityCoordinates(hymn.Leads, Vector2.Zero));
            return;
        }

        if (ent.Comp.Seeks)
        {
            ent.Comp.Seeks = false;
            _steering.Unregister(ent);
        }

        if (distance < Close)
            ent.Comp.Astray = null;
        else
            ent.Comp.Astray ??= now;

        if ((_timing.CurTick.Value + (uint) ent.Owner.Id) % DoorEvery == 0)
            _table.OpenDoors(ent, hymn.Leads);
        if (distance < (ent.Comp.Moving ? 0.15f : 0.45f))
        {
            Stand(ent);
            _face.TryFaceCoordinates(ent, hymn.At.Position, xform);
            _table.Pose(ent, stopped);
            return;
        }

        _table.Pose(ent, false);
        if (CompOrNull<MovementSpeedModifierComponent>(ent)?.CurrentWalkSpeed <= 0f)
            return;

        var speed = Math.Min(distance / 0.35f, Fastest);
        _table.Push((ent, mover), (-_mover.GetParentGridAngle(mover)).RotateVec(off / distance), speed);
        if (ent.Comp.Moving)
            return;

        ent.Comp.Moving = true;
        var ev = new SpriteMoveEvent(true);
        RaiseLocalEvent(ent, ref ev);
    }

    private void Stand(Entity<WGFollowsHerComponent> ent)
    {
        if (!ent.Comp.Moving)
            return;

        ent.Comp.Moving = false;
        if (TryComp<InputMoverComponent>(ent, out var mover))
            mover.CurTickWalkMovement = mover.CurTickSprintMovement = Vector2.Zero;

        var ev = new SpriteMoveEvent(false);
        RaiseLocalEvent(ent, ref ev);
    }

    /// <summary>Once a second: who has turned back, who has left the Shard, and who has come to a station.</summary>
    private void Mind(TimeSpan now)
    {
        if (_alarm.Rung)
        {
            foreach (var hymn in _hymns)
            {
                if (now < hymn.Source.Comp.NextDoubt)
                    continue;

                hymn.Source.Comp.NextDoubt = now + DoubtEvery;
                foreach (var uid in hymn.Source.Comp.Followers.ToArray())
                {
                    if (_random.Prob(Doubt) && TryComp<WGFollowsHerComponent>(uid, out var doubts))
                        TurnBack((uid, doubts));
                }
            }
        }

        var brought = new Dictionary<EntityUid, int>();
        var all = AllFollowers();
        foreach (var ent in all)
        {
            if (ent.Comp.SitsBy is { } by)
            {
                SitDown(ent, by, now);
                continue;
            }

            if (!ent.Comp.Off)
            {
                if (_world.OnWorld(Transform(ent).MapUid))
                {
                    // It has gone out, or somebody has gone off with it.
                    if (!_hymns.Concat(_files).Any(hymn => hymn.Source.Owner == ent.Comp.Source && hymn.At.MapId == Transform(ent).MapID))
                        TurnBack(ent);
                    continue;
                }

                Off(ent);
            }

            if (ent.Comp.Ashore is { } ashore)
            {
                if (now - ashore > StayFor && !Watched(ent))
                    QueueDel(ent);
                continue;
            }

            if (!AtAStation(ent))
                continue;

            ent.Comp.Ashore = now;
            LeaveFile(ent);
            if (PaidFor(ent, ent.Comp.By) is { } led)
                brought[led] = brought.GetValueOrDefault(led) + 1;
        }

        foreach (var (led, count) in brought)
        {
            Thank(led, count);
            var ev = new WGProcessionBroughtEvent(led, count);
            RaiseLocalEvent(ref ev);
        }
    }

    private List<Entity<WGFollowsHerComponent>> AllFollowers()
    {
        var all = new List<Entity<WGFollowsHerComponent>>();
        var query = EntityQueryEnumerator<WGFollowsHerComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!TerminatingOrDeleted(uid))
                all.Add((uid, comp));
        }

        return all;
    }

    /// <summary>One of them has got off the Shard. Their line has nobody any more.</summary>
    private void Off(Entity<WGFollowsHerComponent> ent)
    {
        ent.Comp.Off = true;
        ent.Comp.By = CompOrNull<WGProcessionComponent>(ent.Comp.Source)?.By ?? (HasComp<WGLeadsFileComponent>(ent.Comp.Source) ? ent.Comp.Source : null);
        if (TryComp<WGTimetableWalkerComponent>(ent, out var walker))
            _table.Release((ent, walker));
        _table.SetEyes(ent, true);
        Log.Info($"{ToPrettyString(ent)} has been brought off the Shard by {ToPrettyString(ent.Comp.By)}.");
    }

    private void SitDown(Entity<WGFollowsHerComponent> ent, TimeSpan by, TimeSpan now)
    {
        if (ent.Comp.Seat is not { } seat || TerminatingOrDeleted(seat) || ent.Comp.Sitter is not { } sitter)
        {
            RemComp<WGFollowsHerComponent>(ent);
            return;
        }

        var near = (_transform.GetWorldPosition(ent) - _transform.GetWorldPosition(seat)).Length() < AtSeat;
        if (!near && (now < by || Watched(ent)))
            return;

        _steering.Unregister(ent);
        _pews.Return(seat, sitter);
        QueueDel(ent);
    }

    /// <summary>Whether any player is near enough to see somebody.</summary>
    public bool Watched(EntityUid uid)
    {
        var at = _transform.GetMapCoordinates(uid);
        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var player, out _, out var xform))
        {
            if (xform.MapID == at.MapId && !_eyes.IsUnseen(player, at.Position - _transform.GetWorldPosition(xform)))
                return true;
        }

        return false;
    }

    /// <summary>Whether somebody is at a station: on it, or on a ship that lies beside it.</summary>
    public bool AtAStation(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is { } on && _ships.IsStation(on))
            return true;

        var at = _transform.GetMapCoordinates(uid);
        var stations = EntityQueryEnumerator<StationMember, Robust.Shared.Map.Components.MapGridComponent, TransformComponent>();
        while (stations.MoveNext(out var station, out _, out var grid, out var place))
        {
            // A ship somebody has bought is a station of its own.
            if (place.MapID == at.MapId && _ships.IsStation(station) && _transform.GetWorldMatrix(place).TransformBox(grid.LocalAABB).Enlarged(AtStation).Contains(at.Position))
                return true;
        }

        return false;
    }

    /// <summary>One of them is ashore: they walk behind nobody any more, and hold nobody's place in the file.</summary>
    private void LeaveFile(Entity<WGFollowsHerComponent> ent)
    {
        if (TryComp<WGProcessionComponent>(ent.Comp.Source, out var file))
            file.Followers.Remove(ent);
        _steering.Unregister(ent);
    }

    /// <summary>
    /// Who is thanked for somebody who was brought home: whoever led them, or if they are gone the nearest player who
    /// isn't of the Choir. Nobody, if it was one of the Shard's own who led them.
    /// </summary>
    public EntityUid? PaidFor(EntityUid uid, EntityUid? led)
    {
        if (led is { } by && !TerminatingOrDeleted(by))
        {
            if (_world.Belongs(by))
                return null;

            if (HasComp<ActorComponent>(by))
                return by;
        }

        var at = _transform.GetMapCoordinates(uid);
        EntityUid? nearest = null;
        var best = PaidWithin;
        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var player, out _, out var xform))
        {
            var off = (_transform.GetWorldPosition(xform) - at.Position).Length();
            if (xform.MapID != at.MapId || off >= best || !_mobs.IsAlive(player) || _world.Belongs(player))
                continue;

            (best, nearest) = (off, player);
        }

        return nearest;
    }

    /// <summary>What there is for whoever led them off.</summary>
    private void Thank(EntityUid led, int count)
    {
        _contracts.GrantStanding(led, Thankful, count, Loc.GetString("wg-cathedral-follow-standing", ("count", count)));
        using (_bankLedger.Reason(WGBankLedgerKind.Reward, Loc.GetString("wg-bank-ledger-note-cathedral-home")))
            _bank.TryBankDeposit(led, Worth * count);
        if (TryComp<ActorComponent>(led, out var actor))
            _chats.DispatchServerMessage(actor.PlayerSession, Loc.GetString("wg-cathedral-follow-thanks", ("count", count), ("pay", Worth * count)));
    }
}
