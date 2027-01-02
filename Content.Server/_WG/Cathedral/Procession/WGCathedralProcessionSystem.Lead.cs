using System.Linq;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server.Popups;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Returned;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.Procession;

/// <summary>On a player who has some of the Shard's people walk behind them, and no hymn.</summary>
[RegisterComponent, Access(typeof(WGCathedralProcessionSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGLeadsFileComponent : Component
{
    /// <summary>Until when they do.</summary>
    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>
/// Lets the Choir and the returned dead have the Shard's people walk with them, and anybody at all once none of its
/// chapels is left to it. Beadles follow only the Choir, by the squad.
/// </summary>
public sealed partial class WGCathedralProcessionSystem
{
    /// <summary>How many go with somebody, with one of the Choir once the Precentor is gone, and with a crew once it is only a place.</summary>
    public const int File = 6, FileAlone = 12, WithCrew = 12;

    /// <summary>Tiles from somebody who is asked within which the others come as well.</summary>
    private const float Beckons = 7f;

    private static readonly TimeSpan LedFor = TimeSpan.FromMinutes(5);

    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;

    /// <summary>Those who are led by one of their own.</summary>
    private readonly List<Hymn> _files = new();

    private void InitializeLeading()
    {
        SubscribeLocalEvent<WGTimetableWalkerComponent, GetVerbsEvent<Verb>>(OnWalkerVerbs);
    }

    /// <summary>Whether somebody on the Shard can have its people walk with them.</summary>
    private bool MayLead(EntityUid mob)
    {
        return HasComp<ActorComponent>(mob) && _mobs.IsAlive(mob) && (IsTheirs(mob) || _chapels.IsStill) && _world.OnWorld(Transform(mob).MapUid);
    }

    /// <summary>Whether somebody who belongs to the Shard has a will of their own.</summary>
    private bool IsTheirs(EntityUid mob) => _world.IsChoir(mob) || HasComp<WGKeepsTimeComponent>(mob);

    /// <summary>How many more somebody can have with them, beadles among them. Those who came by one ship share what a crew can have.</summary>
    public int Room(EntityUid leader)
    {
        if (!IsTheirs(leader))
        {
            var (ship, with) = (_world.CameBy(leader), 0);
            var files = EntityQueryEnumerator<WGLeadsFileComponent, WGProcessionComponent>();
            while (files.MoveNext(out var uid, out _, out var led))
            {
                if (uid == leader || ship != null && _world.CameBy(uid) == ship)
                    with += led.Followers.Count;
            }

            return WithCrew - with;
        }

        var most = _world.IsChoir(leader) && _pews.TryGet(out var nave) && nave.Value.Comp.Precentor == null ? FileAlone : File;
        return most - (CompOrNull<WGProcessionComponent>(leader)?.Followers.Count ?? 0) - _garrison.Led(leader);
    }

    private void OnWalkerVerbs(Entity<WGTimetableWalkerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !_mobs.IsAlive(ent) || !MayLead(args.User))
            return;

        var user = args.User;
        if (ent.Comp.Squad >= 0)
        {
            if (!_world.IsChoir(user) || _garrison.SquadNumber(ent) is not { } squad)
                return;

            var follows = _garrison.Leader(squad) == user;
            if (follows || _garrison.Leader(squad) == null)
            {
                args.Verbs.Add(Tell("wg-cathedral-order-come", 3, () => Take(ent, user, squad, false)));
                args.Verbs.Add(Tell("wg-cathedral-order-hold", 2, () => Take(ent, user, squad, true)));
            }

            if (follows)
                args.Verbs.Add(Tell("wg-cathedral-order-go", 1, () => _garrison.Dismiss(squad)));
            return;
        }

        if (TryComp<WGFollowsHerComponent>(ent, out var led))
        {
            if (led.Source == user)
                args.Verbs.Add(Tell("wg-cathedral-order-go", 1, () => TurnBack((ent, led))));
            return;
        }

        if (ent.Comp.Lost)
            return;

        args.Verbs.Add(Tell("wg-cathedral-order-come", 3, () => Beckon(user, ent, false)));
        args.Verbs.Add(Tell("wg-cathedral-order-come-all", 2, () => Beckon(user, ent, true)));
    }

    private Verb Tell(string text, int priority, Action act)
    {
        return new Verb { Text = Loc.GetString(text), Priority = priority, Act = act };
    }

    /// <summary>Has a squad of beadles go with one of the Choir, if there is room for it.</summary>
    private void Take(EntityUid beadle, EntityUid user, int squad, bool hold)
    {
        if (!MayLead(user) || _garrison.Leader(squad) != user && Room(user) < 1)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-order-full"), beadle, user);
            return;
        }

        _garrison.Lead(squad, user, hold);
        _table.Say(beadle, Loc.GetString(hold ? "wg-cathedral-order-beadle-hold" : "wg-cathedral-order-beadle"));
    }

    /// <summary>Has one of those who walk the roads go with somebody, and whoever walks near them as well if they are all asked.</summary>
    public int Beckon(EntityUid user, EntityUid first, bool all)
    {
        if (!MayLead(user) || Room(user) < 1)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-order-full"), first, user);
            return 0;
        }

        var at = _transform.GetWorldPosition(first);
        var asked = new List<(Entity<WGTimetableWalkerComponent> Who, float Off)>();
        var walkers = EntityQueryEnumerator<WGTimetableWalkerComponent, TransformComponent>();
        while (walkers.MoveNext(out var uid, out var walker, out var xform))
        {
            if (walker.Squad >= 0 || walker.Lost || xform.MapUid != Transform(first).MapUid || !_mobs.IsAlive(uid) || uid != first && !all)
                continue;

            var off = (_transform.GetWorldPosition(xform) - at).Length();
            if (off <= Beckons)
                asked.Add(((uid, walker), off));
        }

        var file = EnsureComp<WGProcessionComponent>(user);
        // Whoever leads them away goes on doing so for as long as there is nothing to call them back.
        var theirs = IsTheirs(user);
        EnsureComp<WGLeadsFileComponent>(user).Until = theirs ? _timing.CurTime + LedFor : TimeSpan.MaxValue;
        var come = asked.OrderBy(one => one.Off).Take(Room(user)).ToList();
        foreach (var (who, _) in come)
        {
            _table.Guide(who, true);
            // They keep their eyes shut if it is one of them who asks.
            _table.SetEyes(who, !theirs);
            Join((user, file), who, null, null);
            if (!theirs && _random.Prob(Speaks))
                _table.Say(who, Loc.GetString($"wg-cathedral-follow-{_random.Next(Lines) + 1}"));
        }

        return come.Count;
    }

    /// <summary>Finds those who lead somebody, and has them let go once their time is over.</summary>
    private void GatherFiles(TimeSpan now)
    {
        _files.Clear();
        var leaders = EntityQueryEnumerator<WGLeadsFileComponent, WGProcessionComponent>();
        while (leaders.MoveNext(out var uid, out var leads, out var file))
        {
            if (file.Followers.Count > 0 && now < leads.Until && MayLead(uid))
            {
                _files.Add(new Hymn((uid, file), uid, _transform.GetMapCoordinates(uid), 0f));
                continue;
            }

            foreach (var follower in file.Followers.ToArray())
            {
                if (!TryComp<WGFollowsHerComponent>(follower, out var follows))
                    continue;

                // Those who are off it already don't go back.
                if (_world.OnWorld(Transform(follower).MapUid))
                    TurnBack((follower, follows));
                else if (!follows.Off)
                    Off((follower, follows));
            }

            RemCompDeferred<WGLeadsFileComponent>(uid);
            RemCompDeferred<WGProcessionComponent>(uid);
        }
    }

    /// <summary>A sermon: everybody who follows the Sultan's hymn hears it, and goes back.</summary>
    public void CallBack()
    {
        foreach (var hymn in _hymns)
        {
            if (TerminatingOrDeleted(hymn.Leads) || TerminatingOrDeleted(hymn.Source) || !_world.OnWorld(Transform(hymn.Leads).MapUid))
                continue;

            foreach (var follower in hymn.Source.Comp.Followers.ToArray())
            {
                if (TryComp<WGFollowsHerComponent>(follower, out var follows))
                    TurnBack((follower, follows));
            }
        }
    }
}
