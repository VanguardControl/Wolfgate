using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Numob;
using Content.Server.Chat.Systems;
using Content.Server.NPC.HTN;
using Content.Shared.Ghost;
using Content.Shared.Mobs;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.Steeple;

/// <summary>What the Chandler is doing.</summary>
public enum WGSnuffStage : byte
{
    None,
    Go,
    Wait,
    Sit,
}

/// <summary>The Chandler's body, which walks between candles and decks while anybody is in the steeple. Holding or feeding them stops it.</summary>
public sealed partial class WGChandlerSystem : IMobJob
{
    /// <summary>Tiles from a stair at which somebody is at it, and that they come out from it.</summary>
    private const float Foot = 1.7f, Off = 1.4f;

    private static readonly string[] Asks = { "how many", "how long", "how much", "are left", "what number" };

    private void InitializeWalk()
    {
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<WGChandlerComponent, MobStateChangedEvent>(OnFell);
        SubscribeLocalEvent<MobOfferEvent>(OnOffer);
    }

    /// <summary>Sees to it that there is a Chandler where one could be met, and that they are on their way to the next candle.</summary>
    private void Walk(Entity<WGCathedralLandComponent> ground, WGSteepleComponent steeple, int target, TimeSpan now)
    {
        Rest(steeple);
        var near = Near(steeple);
        if (steeple.Chandler is { } old && !Mind(ground, steeple, old, near, now))
            steeple.Chandler = null;

        if (steeple.Chandler == null && steeple.Back == null && near)
            Come(ground, steeple);

        if (Working(steeple) is not { } uid || !TryComp<WGChandlerComponent>(uid, out var chandler) || chandler.Pole != null)
            return;

        // Sent back before its time, the rest are blown out one after another. They stand and look up until that is over.
        if (steeple.Burns && steeple.Burning - target > 1)
            return;

        var candle = steeple.Wrong.Count > 0 ? steeple.Wrong[0] : Next(steeple, target);
        if (chandler.Candle != candle)
        {
            chandler.Candle = candle;
            chandler.Revision++;
        }

        if (steeple.Tells is { } tells && now >= tells)
        {
            steeple.Tells = null;
            Tell(steeple, uid);
        }
    }

    /// <summary>The candle they go and wait at. None once the last is lit again.</summary>
    private static int Next(WGSteepleComponent steeple, int target)
    {
        if (steeple.Burns)
            return Math.Max(1, steeple.Burning);

        return target >= WGSteepleClock.Candles && steeple.Burning >= WGSteepleClock.Candles ? WGSteepleClock.Candles : steeple.Burning + 1;
    }

    /// <summary>Whether a player is anywhere they could come upon the Chandler.</summary>
    private bool Near(WGSteepleComponent steeple)
    {
        return _world.Visitors().Any(visitor => !HasComp<GhostComponent>(visitor.Mob) && Inside(steeple, visitor.Mob));
    }

    /// <summary>Whether somebody is on one of the decks or in the church below.</summary>
    private bool Inside(WGSteepleComponent steeple, EntityUid mob)
    {
        var storey = StoreyOf(steeple, mob);
        return storey >= 0 && (_transform.GetWorldPosition(mob) - steeple.Stairs[storey]).Length() < (storey == 0 ? InChurch : OnDeck);
    }

    /// <summary>Looks after whoever has the pole. False once they no longer have it.</summary>
    private bool Mind(Entity<WGCathedralLandComponent> ground, WGSteepleComponent steeple, EntityUid uid, bool near, TimeSpan now)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<WGChandlerComponent>(uid, out var chandler))
            return false;

        if (chandler.Pole is { } pole)
        {
            if (!Keeps(steeple, uid, pole))
                Leave(uid);
            return Has(uid);
        }

        if (!_mobs.IsAlive(uid))
        {
            // Whoever is only down gets no further tonight either.
            if (chandler.State == WGKeeping.Keeps && !chandler.ByChoir)
                steeple.Back = now + Without;
            RemCompDeferred<WGChandlerComponent>(uid);
            return false;
        }

        if (chandler.State != WGKeeping.Keeps)
        {
            if (now < chandler.Until || !Unseen(_transform.GetMapCoordinates(uid)))
                return true;

            Go((uid, chandler));
            return false;
        }

        // With nobody anywhere near, only the time matters.
        if (!near)
        {
            QueueDel(uid);
            return false;
        }

        if (CompOrNull<PullableComponent>(uid)?.Puller is not { } puller || _world.IsChoir(puller))
            chandler.Held = null;
        else if (now - (chandler.Held ??= now) >= HoldFor)
        {
            Stop(steeple, (uid, chandler), now);
            _popup.PopupEntity(Loc.GetString("wg-cathedral-chandler-stops"), uid, puller, PopupType.Medium);
            return true;
        }

        Climb(ground, steeple, (uid, chandler));
        return true;
    }

    /// <summary>Takes away one that was stopped. What they were given wasn't theirs, and stays where they sat.</summary>
    private void Go(Entity<WGChandlerComponent> ent)
    {
        if (ent.Comp.Given is { } given)
            _hands.TryDrop(ent.Owner, given, checkActionBlocker: false);
        QueueDel(ent);
    }

    /// <summary>One that the Choir puts down themselves is followed by the next at once.</summary>
    private void OnFell(Entity<WGChandlerComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.OldMobState == MobState.Alive)
            ent.Comp.ByChoir = _blows.Answers(args).Any(_world.IsChoir);
    }

    /// <summary>Somebody has the pole and stands at the next candle, once nobody would see them come.</summary>
    private void Come(Entity<WGCathedralLandComponent> ground, WGSteepleComponent steeple)
    {
        if (!TryComp<WGTimetableComponent>(ground, out var table))
            return;

        var place = steeple.Places[Next(steeple, steeple.Burning) - 1];
        if (!Unseen(_transform.ToMapCoordinates(place.Stand)))
            return;

        var uid = _table.MakePilgrim((ground, table), _random.Next(100000), place.Stand);
        steeple.Chandler = uid;
        EnsureComp<WGChandlerComponent>(uid);
        _meta.SetEntityName(uid, Loc.GetString("wg-cathedral-chandler"));
        _table.SetEyes(uid, false);
        _hands.TryPickupAnyHand(uid, SpawnAttachedTo(Pole, place.Stand), checkActionBlocker: false);
    }

    /// <summary>They sit down where they are, and until the hand has gone once round nobody puts anything out.</summary>
    private void Stop(WGSteepleComponent steeple, Entity<WGChandlerComponent> chandler, TimeSpan now)
    {
        chandler.Comp.State = WGKeeping.Sits;
        chandler.Comp.Until = steeple.Back is { } back && back > now ? back : now + Without;
        chandler.Comp.Held = null;
        chandler.Comp.Revision++;
        steeple.Back = chandler.Comp.Until;
        steeple.Tells = null;
        _jobs.DropPlan(chandler);
        _table.Pose(chandler, true);
        _table.Say(chandler, Loc.GetString("wg-cathedral-chandler-what"));
        Log.Info($"{ToPrettyString(chandler)} has stopped putting out the candles.");
    }

    private void OnOffer(ref MobOfferEvent args)
    {
        if (args.Handled || !TryComp<WGChandlerComponent>(args.Mob, out var chandler) || chandler.State != WGKeeping.Keeps || chandler.Pole != null || _world.IsChoir(args.Giver)
            || !TryGet(out _, out var steeple))
            return;

        // Their hands are full of the pole. They look at what they were given, and sit down to do it.
        args.Handled = _hands.TryPickupAnyHand(args.Mob, args.Item);
        if (!args.Handled)
            return;

        chandler.Given = args.Item;
        Stop(steeple, (args.Mob, chandler), _timing.CurTime);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-chandler-given"), args.Mob, args.Giver, PopupType.Medium);
    }

    /// <summary>It is the only straight answer on the world.</summary>
    private void OnSpoke(EntitySpokeEvent args)
    {
        if (args.Channel != null || HasComp<WGChandlerComponent>(args.Source) || !TryGet(out _, out var steeple) || Working(steeple) is not { } chandler || Has(chandler)
            || _timing.CurTime < steeple.Answered + AnswerEvery || Left(steeple) == 0
            || !_transform.InRange(Transform(args.Source).Coordinates, Transform(chandler).Coordinates, Beside)
            || !Asks.Any(ask => WGCathedralNewsSystem.Says(_words.Meant(args), ask)))
            return;

        steeple.Answered = _timing.CurTime;
        _table.Say(chandler, Number(Left(steeple)));
    }

    /// <summary>One line for whoever walks with them. None twice in a rising.</summary>
    private void Tell(WGSteepleComponent steeple, EntityUid chandler)
    {
        var left = Enumerable.Range(1, Lines).Where(line => !steeple.Told.Contains(line)).ToList();
        if (left.Count == 0)
            return;

        var pick = _random.Pick(left);
        steeple.Told.Add(pick);
        _table.Say(chandler, Loc.GetString($"wg-cathedral-chandler-{pick}"));
    }

    private bool Unseen(MapCoordinates at) => _table.IsUnseen(at);

    /// <summary>The storey of the steeple somebody is on, or -1.</summary>
    private int StoreyOf(WGSteepleComponent steeple, EntityUid uid)
    {
        var map = Transform(uid).MapUid;
        for (var storey = 0; storey < steeple.Stairs.Count; storey++)
        {
            if (_transform.GetMap(steeple.Places[storey * WGSteepleClock.Each].At) == map)
                return storey;
        }

        return -1;
    }

    /// <summary>Where they walk to: the candle, or the stair towards it.</summary>
    private EntityCoordinates? Goal(WGSteepleComponent steeple, Entity<WGChandlerComponent> chandler, out bool stair)
    {
        stair = false;
        if (chandler.Comp.Candle < 1 || chandler.Comp.Candle > steeple.Places.Count)
            return null;

        var place = steeple.Places[chandler.Comp.Candle - 1];
        var on = StoreyOf(steeple, chandler);
        if (on < 0 || on == place.Storey)
            return on < 0 ? null : place.Stand;

        stair = true;
        return new EntityCoordinates(Transform(chandler).MapUid!.Value, steeple.Stairs[place.Storey < on ? on - 1 : on]);
    }

    /// <summary>Takes them from one end of a stair to the other, or straight to where they are going if nobody sees it. No path leads there.</summary>
    private void Climb(Entity<WGCathedralLandComponent> ground, WGSteepleComponent steeple, Entity<WGChandlerComponent> chandler)
    {
        if (Goal(steeple, chandler, out var stair) is not { } goal || !stair)
            return;

        var place = steeple.Places[chandler.Comp.Candle - 1];
        var here = _transform.GetMapCoordinates(chandler);
        if (Unseen(here) && Unseen(_transform.ToMapCoordinates(place.Stand)))
        {
            _transform.SetCoordinates(chandler, place.Stand);
            chandler.Comp.Revision++;
            return;
        }

        var foot = _transform.ToMapCoordinates(goal).Position;
        if ((here.Position - foot).Length() > Foot)
            return;

        var on = StoreyOf(steeple, chandler);
        _transform.SetCoordinates(chandler, _squads.Footing(Floor(ground, on + Math.Sign(place.Storey - on)), foot + Vector2.Normalize(Middle(steeple) - foot) * Off));
        chandler.Comp.Revision++;
    }

    /// <summary>The middle of the well, the same on every storey.</summary>
    private Vector2 Middle(WGSteepleComponent steeple)
    {
        return steeple.Places.Take(WGSteepleClock.Each).Aggregate(Vector2.Zero, (sum, one) => sum + _transform.ToMapCoordinates(one.At).Position) / WGSteepleClock.Each;
    }

    /// <summary>Where to stand on a storey straight across the well from a stair.</summary>
    public EntityCoordinates Across(WGSteepleComponent steeple, EntityUid floor, Vector2 stair)
    {
        return _squads.Footing(floor, Middle(steeple) * 2f - stair);
    }

    /// <summary>A ship has tied up at the top.</summary>
    public void Somebody()
    {
        if (!TryGet(out _, out var steeple) || Working(steeple) is not { } chandler)
            return;

        var somebody = Loc.GetString("wg-cathedral-chandler-somebody");
        if (Has(chandler))
            _popup.PopupEntity(somebody, chandler, chandler);
        else
            _table.Say(chandler, somebody);
    }

    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<WGSnuffStage>();

    string IMobJob.JobName => "Snuff";
    MobJobCategory IMobJob.Category => MobJobCategory.Duty;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    MobAbility IMobJob.Requires(EntityUid mob) => MobAbility.Walks;
    int IMobJob.Revision(EntityUid mob) => CompOrNull<WGChandlerComponent>(mob)?.Revision ?? 0;
    string IMobJob.Stage(EntityUid mob) => SnuffStage(mob).ToString();
    bool IMobJob.CanActInPlace(EntityUid mob, string stage) => stage is nameof(WGSnuffStage.Wait) or nameof(WGSnuffStage.Sit);

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        return stage is nameof(WGSnuffStage.Wait) or nameof(WGSnuffStage.Sit)
            ? MobJobSystem.Until(SnuffStage(mob).ToString() != stage)
            : HTNOperatorStatus.Finished;
    }

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        range = 0.6f;
        goal = default;
        if (!TryComp<WGChandlerComponent>(mob, out var chandler) || !TryGet(out _, out var steeple) || Goal(steeple, (mob, chandler), out var stair) is not { } to)
            return false;

        goal = to;
        if (stair)
            range = Foot - 0.3f;
        return true;
    }

    private WGSnuffStage SnuffStage(EntityUid mob)
    {
        if (!TryComp<WGChandlerComponent>(mob, out var chandler))
            return WGSnuffStage.None;

        if (chandler.State != WGKeeping.Keeps)
            return WGSnuffStage.Sit;

        if (!TryGet(out _, out var steeple) || Goal(steeple, (mob, chandler), out var stair) is not { } to)
            return WGSnuffStage.None;

        return !stair && _transform.InRange(Transform(mob).Coordinates, to, 0.8f) ? WGSnuffStage.Wait : WGSnuffStage.Go;
    }
}
