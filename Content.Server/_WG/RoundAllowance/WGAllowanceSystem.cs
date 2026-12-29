using System.Globalization;
using System.Linq;
using Content.Server._WG.RoundSetup;
using Content.Server._WG.SectorControl.Systems;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Shared._WG.RoundAllowance;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Systems;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RoundAllowance;

/// <summary>
/// The round allowance: how much of a payment is paid, by what the account and its crew were paid already this round. A
/// payment is counted at its full price for the account that gets it and for its crew, and pays the smaller of what the two
/// allow. The counts go by account, never by body, character or crew membership, so nothing a player does resets them.
/// </summary>
public sealed partial class WGAllowanceSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private WGPresenceSystem _presence = default!;
    [Dependency] private WGRoundSetupSystem _crews = default!;

    private static readonly TimeSpan SampleInterval = TimeSpan.FromMinutes(1);

    /// <summary>What each account was paid this round, before any reduction.</summary>
    private readonly Dictionary<NetUserId, long> _counts = new();
    private readonly Dictionary<int, CrewCount> _crewCounts = new();

    /// <summary>The steps each player was told about, their own and each crew's.</summary>
    private readonly HashSet<(NetUserId User, int? Crew, int Step)> _told = new();
    private TimeSpan _nextSample;

    /// <summary>
    /// A crew's count, held as what each member brought or earned in it. A member who left stays in with what they had then;
    /// one who comes back is brought up to date, so nobody is counted twice.
    /// </summary>
    private sealed class CrewCount
    {
        public readonly Dictionary<NetUserId, long> Members = new();

        /// <summary>Minutes each member was seen playing in the crew.</summary>
        public readonly Dictionary<NetUserId, int> Minutes = new();

        /// <summary>When each member was last seen in the crew.</summary>
        public readonly Dictionary<NetUserId, TimeSpan> Seen = new();

        public long Total => Members.Values.Sum();
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Reset());
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextSample)
            return;

        _nextSample = _timing.CurTime + SampleInterval;
        Sample();
    }

    /// <summary>Forgets every count, as a new round does.</summary>
    public void Reset()
    {
        _counts.Clear();
        _crewCounts.Clear();
        _told.Clear();
    }

    /// <summary>
    /// Notes who is in which crew, and counts a minute for every member who is playing: alive, in the round in whatever body
    /// they have now, and at the keyboard.
    /// </summary>
    public void Sample()
    {
        foreach (var session in _players.Sessions)
        {
            if (SyncCrew(session.UserId) is { } crew && _presence.IsPresent(session, _cfg.GetCVar(CCVars.AfkTime))
                && Present(session.UserId).Contains(session.UserId))
                crew.Count.Minutes[session.UserId] = crew.Count.Minutes.GetValueOrDefault(session.UserId) + 1;
        }
    }

    /// <summary>
    /// The members of a player's crew a lump of cash is for: connected, and alive or in crit in the round. A clone or a
    /// cyborg is still the member it was.
    /// </summary>
    private HashSet<NetUserId> Present(NetUserId user)
    {
        var present = new HashSet<NetUserId>();
        foreach (var (member, body) in _crews.CrewCharacters(user))
        {
            if (_players.TryGetSessionById(member, out var session) && session.Status == SessionStatus.InGame
                && !HasComp<GhostComponent>(body) && !_mobs.IsDead(body))
                present.Add(member);
        }

        return present;
    }

    /// <summary>Whether payments of a source count toward the allowance and are limited by it.</summary>
    public bool Counts(WGAllowanceSource source)
    {
        return _cfg.GetCVar(source switch
        {
            WGAllowanceSource.CapturedHull => WGAllowanceCVars.CapturedHulls,
            WGAllowanceSource.Scion => WGAllowanceCVars.Scions,
            WGAllowanceSource.Contract => WGAllowanceCVars.Contracts,
            WGAllowanceSource.Bounty => WGAllowanceCVars.Bounties,
            _ => WGAllowanceCVars.Fragments,
        });
    }

    /// <summary>
    /// How much of an amount an account would be paid now. A <paramref name="lump"/> is one sale for a whole crew, such as
    /// the cash for a hull: it counts for the seller and every member who is present, in even parts. With
    /// <paramref name="already"/>, the amount comes on top of that much from the same sale.
    /// </summary>
    public int Quote(WGAllowanceSource source, NetUserId user, int amount, bool lump = false, int already = 0)
    {
        if (already <= 0)
            return Plan(source, user, amount, lump).Paid;

        return (int) Math.Round(Plan(source, user, already + amount, lump).Exact - Plan(source, user, already, lump).Exact);
    }

    /// <summary>
    /// Counts an amount and returns how much of it is paid, and tells whoever gets less for the first time at a step. Call
    /// it once the money is on its way, as nothing takes it back. A payment made bit by bit is charged that way, with
    /// <paramref name="log"/> off, and logs its sum itself.
    /// </summary>
    public WGAllowanceCharge Charge(WGAllowanceSource source, NetUserId user, int amount, bool lump = false, bool log = true)
    {
        var charge = Plan(source, user, amount, lump);
        if (charge.Shares.Count == 0)
            return charge;

        foreach (var (member, share) in charge.Shares)
        {
            _counts[member] = _counts.GetValueOrDefault(member) + share;
        }

        var own = SyncCrew(user)?.Id;
        foreach (var id in charge.Crews)
        {
            // A crew the seller left has no part in what they earn otherwise, so the sale is added to what they had in it.
            if (id != own)
                _crewCounts[id].Members[user] = _crewCounts[id].Members.GetValueOrDefault(user) + amount;
        }

        // The shares of a lump are fractions, so a full payment can come out a hair short.
        if (charge.Exact < charge.Amount - 0.001)
        {
            if (log)
            {
                _adminLog.Add(LogType.Action, LogImpact.Low,
                    $"Round allowance: {Username(user)} is paid {charge.Paid} of {charge.Amount} thalers for {source}, crews [{string.Join(", ", charge.Crews)}], {charge.Shares.Count} accounts");
            }

            Tell(charge, user);
        }

        return charge;
    }

    /// <summary>Where a player and their crew stand, or null while nothing is limited.</summary>
    public WGAllowanceView? View(NetUserId user)
    {
        if (!Enum.GetValues<WGAllowanceSource>().Any(Counts))
            return null;

        var view = new WGAllowanceView { Player = Standing(PlayerCurve(), _counts.GetValueOrDefault(user)) };
        if (SyncCrew(user) is { } crew)
            view.Crew = Standing(CrewCurve(crew.Count), crew.Count.Total);
        return view;
    }

    private static WGAllowanceStanding Standing(WGAllowanceCurve curve, long counted)
    {
        return new WGAllowanceStanding(counted, curve.Left(counted), curve.Percent(curve.StepAt(counted)));
    }

    /// <summary>Works out a payment without counting it.</summary>
    private WGAllowanceCharge Plan(WGAllowanceSource source, NetUserId user, int amount, bool lump)
    {
        var shares = new Dictionary<NetUserId, long>();
        if (amount <= 0 || !Counts(source))
            return new WGAllowanceCharge(amount, amount, shares, new List<int>());

        var crews = new List<(int Id, CrewCount Count)>();
        var current = SyncCrew(user);
        if (current is { } crew)
            crews.Add(crew);

        if (lump)
        {
            var members = current == null ? new HashSet<NetUserId>() : Present(user);
            members.Add(user);
            foreach (var member in members)
            {
                shares[member] = amount / members.Count;
            }

            shares[user] += amount % members.Count;
            AddLeftCrews(user, current?.Id, crews);
        }
        else
        {
            shares[user] = amount;
        }

        var accounts = shares.Select(share => (_counts.GetValueOrDefault(share.Key), (double) share.Value / amount)).ToList();
        var limits = crews.Select(entry => (entry.Count.Total, CrewCurve(entry.Count))).ToList();
        return new WGAllowanceCharge(amount, WGAllowanceCurve.Flow(amount, PlayerCurve(), accounts, limits), shares,
            crews.Select(entry => entry.Id).ToList());
    }

    /// <summary>
    /// Adds the crews a seller left a short while ago: a sale right after still counts for the crew it was made with.
    /// </summary>
    private void AddLeftCrews(NetUserId user, int? current, List<(int Id, CrewCount Count)> crews)
    {
        var window = TimeSpan.FromMinutes(_cfg.GetCVar(WGAllowanceCVars.LeaveMinutes));
        foreach (var (id, crew) in _crewCounts)
        {
            if (id != current && crew.Seen.TryGetValue(user, out var seen) && _timing.CurTime - seen < window)
                crews.Add((id, crew));
        }
    }

    /// <summary>
    /// The crew a player is in, with the counts its members have now: a new crew starts with the sum of theirs, and whoever
    /// joins brings what they have. A count never falls. Null outside a crew.
    /// </summary>
    private (int Id, CrewCount Count)? SyncCrew(NetUserId user)
    {
        if (_crews.CrewIdOf(user) is not { } id)
            return null;

        if (!_crewCounts.TryGetValue(id, out var crew))
            _crewCounts[id] = crew = new CrewCount();

        foreach (var member in _crews.CrewMembers(user))
        {
            crew.Seen[member] = _timing.CurTime;
            if (_counts.TryGetValue(member, out var count))
                crew.Members[member] = Math.Max(count, crew.Members.GetValueOrDefault(member));
        }

        return (id, crew);
    }

    private WGAllowanceCurve PlayerCurve() => Curve(_cfg.GetCVar(WGAllowanceCVars.PlayerStep));

    private WGAllowanceCurve CrewCurve(CrewCount crew)
    {
        var least = _cfg.GetCVar(WGAllowanceCVars.CrewStepMin);
        if (least <= 0)
            return Curve(0);

        var needed = _cfg.GetCVar(WGAllowanceCVars.ActiveMinutes);
        var active = crew.Minutes.Values.Count(minutes => minutes >= needed);
        var step = (long) active * _cfg.GetCVar(WGAllowanceCVars.CrewStepPerMember);
        return Curve(Math.Max(least, Math.Min(step, _cfg.GetCVar(WGAllowanceCVars.CrewStepMax))));
    }

    private WGAllowanceCurve Curve(long step)
    {
        return new WGAllowanceCurve(step, _cfg.GetCVar(WGAllowanceCVars.SecondShare), _cfg.GetCVar(WGAllowanceCVars.LastShare));
    }

    /// <summary>
    /// Tells everyone a reduced payment was counted for that they or their crew reached a step, once for each. Of a crew the
    /// seller left, only the seller hears.
    /// </summary>
    private void Tell(WGAllowanceCharge charge, NetUserId seller)
    {
        var own = PlayerCurve();
        var current = _crews.CrewIdOf(seller);
        foreach (var member in charge.Shares.Keys)
        {
            var count = _counts.GetValueOrDefault(member);
            var step = own.StepAt(count);
            if (step > 0 && _told.Add((member, null, step)))
                Say(member, "wg-allowance-reached", own, step, count);

            foreach (var id in charge.Crews)
            {
                if (id != current && member != seller)
                    continue;

                var crew = _crewCounts[id];
                var curve = CrewCurve(crew);
                step = curve.StepAt(crew.Total);
                if (step > 0 && _told.Add((member, id, step)))
                    Say(member, "wg-allowance-reached-crew", curve, step, crew.Total);
            }
        }
    }

    private void Say(NetUserId user, string key, WGAllowanceCurve curve, int step, long count)
    {
        if (!_players.TryGetSessionById(user, out var session) || session.Status == SessionStatus.Disconnected)
            return;

        var sources = string.Join(", ", Enum.GetValues<WGAllowanceSource>().Where(Counts)
            .Select(source => Loc.GetString($"wg-allowance-source-{source.ToString().ToLowerInvariant()}")));
        _chat.DispatchServerMessage(session, Loc.GetString(key, ("count", count.ToString("N0", CultureInfo.InvariantCulture)),
            ("percent", curve.Percent(step)), ("sources", sources)));
    }

    private string Username(NetUserId user)
    {
        return _players.TryGetSessionById(user, out var session) ? session.Name : user.ToString();
    }
}
