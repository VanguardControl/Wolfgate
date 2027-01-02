using System.Linq;
using Content.Shared._WG.JoinQueue;
using Robust.Shared.Network;

namespace Content.Server._WG.JoinQueue;

/// <summary>Where someone who is connected is, as far as seats go.</summary>
public enum WGSeatPlace : byte
{
    /// <summary>In the lobby or the character creator.</summary>
    Lobby,

    /// <summary>Watching the round as a ghost.</summary>
    Ghost,

    /// <summary>In a body, alive or dead.</summary>
    Body,
}

/// <summary>Someone who is connected.</summary>
/// <param name="Counts">Whether their seat is one of those there are. Staff the player cap leaves out don't count.</param>
/// <param name="Waits">Whether they wait for a seat when there is none. Staff who bypass the cap and players who skip the queue don't.</param>
public readonly record struct WGSeatPerson(NetUserId User, WGSeatPlace Place, bool Counts = true, bool Waits = true);

/// <summary>What the seats go by.</summary>
/// <param name="Seats">How many people may be in the round.</param>
/// <param name="Offer">How long someone has to take the seat they are offered.</param>
/// <param name="Empty">How long a seat may be without a body while someone waits; zero for ever.</param>
/// <param name="Notice">How long before that its holder is told.</param>
/// <param name="Hold">How long an empty seat or a place in line is kept for someone who disconnects.</param>
public readonly record struct WGSeatRules(int Seats, TimeSpan Offer, TimeSpan Empty, TimeSpan Notice, TimeSpan Hold);

/// <summary>Where someone stands.</summary>
/// <param name="Why">Why they are in line without being ready, if it wasn't their own doing.</param>
/// <param name="Position">
/// Their place in line, 1 being next, or the place they would have if they were ready. 0 for whoever isn't in line or has
/// a seat to take.
/// </param>
/// <param name="Estimate">The guess at the wait in seconds, or <see cref="MsgJoinQueueUpdate.NoEstimate"/>.</param>
/// <param name="Left">What is left of their offer, or of their empty seat while someone waits; null without an end.</param>
public readonly record struct WGSeatView(WGSeatStatus Status, WGSeatNews Why, int Position, int Estimate, TimeSpan? Left);

/// <summary>
/// Who has a seat in the round, who was offered one and who waits for one. It only keeps the books: the caller says who is
/// where and what time it is.
/// </summary>
public sealed class WGSeatBook
{
    private readonly JoinQueueLine _line = new();
    private readonly Dictionary<NetUserId, Seat> _seats = new();

    /// <summary>The open offers. Whoever has one keeps their place in line until they take it.</summary>
    private readonly Dictionary<NetUserId, OpenOffer> _offers = new();

    /// <summary>Since when those with neither a seat nor a place in line have been in the lobby.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _lobby = new();

    /// <summary>Why someone is in line without being ready, if it wasn't their own doing.</summary>
    private readonly Dictionary<NetUserId, WGSeatNews> _why = new();

    /// <summary>Who had a seat when the last round ended.</summary>
    private readonly HashSet<NetUserId> _last = new();

    private readonly HashSet<NetUserId> _present = new();
    private readonly List<(NetUserId User, WGSeatNews News)> _news = new();

    /// <summary>How long each seat has been without a body.</summary>
    private LobbyIdleList _empty = new();

    public WGSeatRules Rules { get; set; }

    /// <summary>Seats that are taken, held for someone or on offer.</summary>
    public int Used => _seats.Values.Count(seat => seat.Counts) + _offers.Count;

    /// <summary>Seats nobody has.</summary>
    public int Free => Math.Max(0, Rules.Seats - Used);

    public int Offers => _offers.Count;

    /// <summary>Everyone in line who takes the next seat, with those who disconnected and whose place is held.</summary>
    public int Waiting => _line.Ready;

    /// <summary>Everyone in line who is connected, with those who let others go first or were offered a seat.</summary>
    public int InLine => _line.Present;

    /// <summary>Everyone in line who takes the next seat and is connected.</summary>
    public int ReadyInLine => _line.ReadyPresent;

    /// <summary>The connected players in line, in order, with those who let others go first.</summary>
    public IEnumerable<NetUserId> Line => _line.PresentUsers;

    public bool HasSeat(NetUserId user) => _seats.ContainsKey(user);

    /// <summary>Whether someone is in line and takes the next seat.</summary>
    public bool IsWaiting(NetUserId user) => _line.IsReady(user);

    /// <summary>How long someone has held their place in line.</summary>
    public TimeSpan WaitedBy(NetUserId user, TimeSpan now) => _line.WaitedBy(user, now);

    /// <summary>Brings the books up to date with who is where, then hands out what seats there are.</summary>
    public void Sync(IReadOnlyCollection<WGSeatPerson> people, TimeSpan now)
    {
        _present.Clear();
        foreach (var person in people)
        {
            _present.Add(person.User);
            Note(person, now);
        }

        DropAbsent(now);
        ExpireOffers(now);
        LineUp(people, now);
        Reclaim(now);
        HandOut(now);
    }

    /// <summary>
    /// Gives someone who wants a body a seat, or a place in line when there is no seat for them. True when they may have one.
    /// </summary>
    public bool TryTake(WGSeatPerson person, TimeSpan now)
    {
        if (_seats.ContainsKey(person.User))
            return true;

        if (CanTake(person, now))
        {
            Give(person, now);
            return true;
        }

        Wait(person.User, now);
        return false;
    }

    /// <summary>Whether there is a seat for someone who wants a body. Unlike <see cref="TryTake"/> it leaves them as they are.</summary>
    public bool CanTake(WGSeatPerson person, TimeSpan now)
    {
        if (_seats.ContainsKey(person.User))
            return true;

        // Whoever is ahead is served first, so a seat that is still free after this is anyone's.
        HandOut(now);
        return person.Place == WGSeatPlace.Body || !person.Waits || _offers.ContainsKey(person.User) || Free > 0;
    }

    /// <summary>Puts someone in line, or makes them ready again in the place they have.</summary>
    public void Wait(NetUserId user, TimeSpan now)
    {
        if (_seats.ContainsKey(user) || _offers.ContainsKey(user))
            return;

        StandInLine(user, now);
        HandOut(now);
    }

    /// <summary>Offers someone in line a seat ahead of the others, free or not. False if they aren't in line or have an offer.</summary>
    public bool OfferNow(NetUserId user, TimeSpan now)
    {
        if (_offers.ContainsKey(user) || !_line.IsPresent(user))
            return false;

        Offer(user, now);
        return true;
    }

    /// <summary>
    /// Lets others go first. An offer goes to the next in line and the place is kept; a seat without a body goes there too,
    /// for a place at the front. Whoever never waits needs no place.
    /// </summary>
    public void Pause(NetUserId user, TimeSpan now)
    {
        if (_seats.TryGetValue(user, out var seat))
        {
            if (seat.Place == WGSeatPlace.Body)
                return;

            _seats.Remove(user);
            _empty.Leave(user);
            if (seat.Waits)
                _line.JoinAhead(user, now);
        }

        _offers.Remove(user);
        _line.SetReady(user, false);
        _why.Remove(user);
        HandOut(now);
    }

    /// <summary>
    /// Someone reached the lobby. That sets the order in which those there get in line, and whoever has a place already
    /// came to play, so they are ready.
    /// </summary>
    public void Arrive(NetUserId user, TimeSpan now)
    {
        _lobby[user] = now;
        _why.Remove(user);
        if (_offers.TryGetValue(user, out var offer))
            _offers[user] = offer with { Ready = true };
        else
            _line.SetReady(user, true);
    }

    /// <summary>
    /// Someone disconnected, in a round or between two. Nothing is offered to them any more, and their place in line is
    /// held for a while.
    /// </summary>
    public void Leave(NetUserId user, TimeSpan now)
    {
        Withdraw(user);
        _line.Drop(user, now);
    }

    /// <summary>The round is over and nobody has a seat. Those who had one come first in the next round, then the line.</summary>
    public void EndRound()
    {
        foreach (var user in _offers.Keys.ToArray())
        {
            Withdraw(user);
        }

        _last.Clear();
        _last.UnionWith(_seats.Keys);
        _seats.Clear();
        _news.Clear();
        _empty = new LobbyIdleList();
    }

    /// <summary>
    /// Hands out the seats of a new round among those who are ready: to those who had one in the last round, then by the
    /// line, then by when they came. A crew's host goes before the crew. Returns those without a seat, who are in line now.
    /// </summary>
    /// <param name="hosts">The host of everyone who is in a crew.</param>
    public List<NetUserId> StartRound(IReadOnlyCollection<WGSeatPerson> ready, IReadOnlyDictionary<NetUserId, NetUserId> hosts, TimeSpan now)
    {
        var people = ready.ToDictionary(person => person.User);
        var without = new List<NetUserId>();
        var order = ready
            .OrderBy(person => _last.Contains(person.User) ? 0 : _line.Contains(person.User) ? 1 : 2)
            .ThenBy(person => _line.IndexOf(person.User))
            .ThenBy(person => _lobby.GetValueOrDefault(person.User, now))
            .ToArray();

        foreach (var person in order)
        {
            if (hosts.TryGetValue(person.User, out var host) && people.TryGetValue(host, out var first))
                GiveOrRefuse(first);

            GiveOrRefuse(person);
        }

        _last.Clear();
        return without;

        void GiveOrRefuse(WGSeatPerson person)
        {
            if (_seats.ContainsKey(person.User) || without.Contains(person.User))
                return;

            if (!person.Waits || Free > 0)
            {
                Give(person, now);
                return;
            }

            StandInLine(person.User, now);
            without.Add(person.User);
        }
    }

    /// <summary>Where someone stands right now.</summary>
    public WGSeatView ViewOf(NetUserId user, TimeSpan now)
    {
        if (_offers.TryGetValue(user, out var offer))
            return new WGSeatView(WGSeatStatus.Offered, WGSeatNews.Nothing, 0, MsgJoinQueueUpdate.NoEstimate, offer.Until - now);

        if (_seats.ContainsKey(user))
        {
            var ends = _line.ReadyPresent > 0 && Rules.Empty > TimeSpan.Zero;
            var left = ends ? _empty.LeftFor(user, now, Rules.Empty, Rules.Notice) : null;
            return new WGSeatView(WGSeatStatus.Seated, WGSeatNews.Nothing, 0, MsgJoinQueueUpdate.NoEstimate, left);
        }

        var ready = _line.IsReady(user);
        if (!_line.Contains(user) || !ready && Free > 0)
        {
            // Nothing to wait for while a seat is free: whoever wants it takes it.
            var status = Free > 0 ? WGSeatStatus.None : WGSeatStatus.Out;
            return new WGSeatView(status, WGSeatNews.Nothing, 0, MsgJoinQueueUpdate.NoEstimate, null);
        }

        var place = _line.PositionOf(user);
        return new WGSeatView(
            ready ? WGSeatStatus.Waiting : WGSeatStatus.Paused,
            _why.GetValueOrDefault(user),
            place,
            _line.EstimateSeconds(place, now),
            null);
    }

    /// <summary>What happened to whose seat since the last call.</summary>
    public List<(NetUserId User, WGSeatNews News)> TakeNews()
    {
        var news = _news.ToList();
        _news.Clear();
        return news;
    }

    private void Note(WGSeatPerson person, TimeSpan now)
    {
        var user = person.User;
        if (person.Place == WGSeatPlace.Body)
        {
            // However they came by it: staff put them there, they were revived, or they came back to it.
            if (!_seats.TryGetValue(user, out var taken))
                taken = Give(person, now);

            taken.Place = WGSeatPlace.Body;
            taken.Counts = person.Counts;
            taken.Waits = person.Waits;
            taken.AwaySince = null;
            _empty.Leave(user);
            return;
        }

        if (_seats.TryGetValue(user, out var seat))
        {
            // The clock starts afresh in the lobby: a character and a job take a while to choose.
            if (!person.Counts || seat.Place == WGSeatPlace.Ghost && person.Place == WGSeatPlace.Lobby)
                _empty.Leave(user);

            if (person.Counts)
                _empty.Enter(user, now);

            seat.Place = person.Place;
            seat.Counts = person.Counts;
            seat.Waits = person.Waits;
            seat.AwaySince = null;
            return;
        }

        if (!person.Waits)
        {
            // They take a seat when they want one, so their place and their offer go to others.
            _offers.Remove(user);
            _line.Remove(user);
        }
        else if (_line.Contains(user))
        {
            // Back in the place that was held for them.
            _line.Join(user, now);
        }

        if (person.Place == WGSeatPlace.Lobby)
            _lobby.TryAdd(user, now);
        else
            _lobby.Remove(user);
    }

    private void DropAbsent(TimeSpan now)
    {
        foreach (var (user, seat) in _seats.ToArray())
        {
            if (_present.Contains(user))
                continue;

            // Someone with a body comes straight back to it, seat or no seat.
            seat.AwaySince ??= now;
            if (seat.Place != WGSeatPlace.Body && now - seat.AwaySince < Rules.Hold)
                continue;

            _seats.Remove(user);
            _empty.Leave(user);
        }

        // The next in line gets the offer, and theirs comes when they are back.
        foreach (var user in _offers.Keys.Where(user => !_present.Contains(user)).ToArray())
        {
            Withdraw(user);
        }

        foreach (var user in _line.PresentUsers.Where(user => !_present.Contains(user)).ToArray())
        {
            _line.Drop(user, now);
        }

        _line.Prune(now, Rules.Hold);
        foreach (var user in _lobby.Keys.Where(user => !_present.Contains(user)).ToArray())
        {
            _lobby.Remove(user);
        }

        foreach (var user in _why.Keys.Where(user => !_line.Contains(user)).ToArray())
        {
            _why.Remove(user);
        }
    }

    private void ExpireOffers(TimeSpan now)
    {
        foreach (var (user, offer) in _offers.ToArray())
        {
            if (now < offer.Until)
                continue;

            _offers.Remove(user);
            if (_line.ReadyPresent == 0)
            {
                // Nobody else wants the seat, so it is still free. If it was one more than there are, they wait on as before.
                if (Free == 0)
                    _line.SetReady(user, offer.Ready);

                continue;
            }

            _why[user] = WGSeatNews.Missed;
            _news.Add((user, WGSeatNews.Missed));
        }
    }

    /// <summary>Puts those in the lobby in line while there is no seat for everyone, in the order they came.</summary>
    private void LineUp(IReadOnlyCollection<WGSeatPerson> people, TimeSpan now)
    {
        if (Free > 0 && _line.ReadyPresent == 0)
            return;

        var newcomers = people
            .Where(person => person is { Place: WGSeatPlace.Lobby, Waits: true }
                && !_seats.ContainsKey(person.User)
                && !_line.Contains(person.User))
            .OrderBy(person => _lobby.GetValueOrDefault(person.User, now))
            .ToArray();

        foreach (var person in newcomers)
        {
            StandInLine(person.User, now);
        }
    }

    /// <summary>Takes back seats that have been without a body too long, as many as there are people waiting for one.</summary>
    private void Reclaim(TimeSpan now)
    {
        var wanted = Rules.Empty > TimeSpan.Zero ? Math.Max(0, _line.ReadyPresent - Free) : 0;
        var (warn, take) = _empty.Review(now, Rules.Empty, Rules.Notice, wanted);
        foreach (var user in warn)
        {
            _news.Add((user, WGSeatNews.Ending));
        }

        foreach (var user in take)
        {
            var waits = _seats.Remove(user, out var seat) && seat.Waits;
            _empty.Leave(user);
            _news.Add((user, WGSeatNews.Ended));
            if (!waits)
                continue;

            _line.JoinAhead(user, now);
            _line.SetReady(user, false);
            _why[user] = WGSeatNews.Ended;
        }
    }

    /// <summary>Offers free seats to the first in line who are ready.</summary>
    private void HandOut(TimeSpan now)
    {
        while (Free > 0 && _line.NextReady is { } user)
        {
            _line.NoteOpening(now);
            Offer(user, now);
        }
    }

    private void Offer(NetUserId user, TimeSpan now)
    {
        _offers[user] = new OpenOffer(now + Rules.Offer, _line.IsReady(user));
        _line.SetReady(user, false);
        _news.Add((user, WGSeatNews.Offered));
    }

    /// <summary>Takes back an offer they haven't missed. They are in line as they were before it.</summary>
    private void Withdraw(NetUserId user)
    {
        if (_offers.Remove(user, out var offer))
            _line.SetReady(user, offer.Ready);
    }

    private void StandInLine(NetUserId user, TimeSpan now)
    {
        _line.Join(user, now);
        _line.SetReady(user, true);
        _why.Remove(user);
        _lobby.Remove(user);
    }

    private Seat Give(WGSeatPerson person, TimeSpan now)
    {
        // Nobody is told of an offer they have taken already.
        _news.RemoveAll(entry => entry.User == person.User);
        _offers.Remove(person.User);
        _line.Remove(person.User);
        _why.Remove(person.User);
        _lobby.Remove(person.User);
        if (person.Counts && person.Place != WGSeatPlace.Body)
            _empty.Enter(person.User, now);

        return _seats[person.User] = new Seat { Place = person.Place, Counts = person.Counts, Waits = person.Waits };
    }

    /// <summary>A seat someone was offered.</summary>
    /// <param name="Until">When it goes to the next in line.</param>
    /// <param name="Ready">Whether they were ready for it. Staff can offer one to someone who lets others go first.</param>
    private readonly record struct OpenOffer(TimeSpan Until, bool Ready);

    private sealed class Seat
    {
        public WGSeatPlace Place;
        public bool Counts;
        public bool Waits;

        /// <summary>When its holder disconnected; null while they are connected.</summary>
        public TimeSpan? AwaySince;
    }
}
