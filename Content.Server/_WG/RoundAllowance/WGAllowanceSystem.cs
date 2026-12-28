using System.Globalization;
using System.Linq;
using Content.Server._WG.RoundSetup;
using Content.Server.Administration.Logs;
using Content.Server.Afk;
using Content.Server.Chat.Managers;
using Content.Shared._WG.RoundAllowance;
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
    [Dependency] private IAfkManager _afk = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobs = default!;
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

    /// <summary>Counts a minute for every crew member who is playing: alive, in the round and at the keyboard.</summary>
    public void Sample()
    {
        foreach (var session in _players.Sessions)
        {
            if (session.Status != SessionStatus.InGame || session.AttachedEntity is not { } body || HasComp<GhostComponent>(body)
                || _mobs.IsDead(body) || _afk.IsAfk(session) || SyncCrew(session.UserId) is not { } crew
                || _crews.CrewInRound(session.UserId).All(member => member.User != session.UserId))
                continue;

            crew.Count.Minutes[session.UserId] = crew.Count.Minutes.GetValueOrDefault(session.UserId) + 1;
        }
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
    /// How much of an amount an account would be paid now. A <paramref name="lump"/> is paid in one piece to a crew, such as
    /// the cash for a hull: it counts for the accounts of all its members in the round, in even parts.
    /// </summary>
    public int Quote(WGAllowanceSource source, NetUserId user, int amount, bool lump = false)
    {
        return Plan(source, user, amount, lump).Paid;
    }

    /// <summary>
    /// Counts an amount and returns how much of it is paid, and tells whoever gets less for the first time at a step. Call
    /// it once the money is on its way: only a <see cref="Refund"/> takes it back.
    /// </summary>
    public WGAllowanceCharge Charge(WGAllowanceSource source, NetUserId user, int amount, bool lump = false)
    {
        var charge = Plan(source, user, amount, lump);
        if (charge.Shares.Count == 0)
            return charge;

        foreach (var (member, share) in charge.Shares)
        {
            _counts[member] = _counts.GetValueOrDefault(member) + share;
        }

        SyncCrew(user);
        if (charge.Paid < charge.Amount)
        {
            _adminLog.Add(LogType.Action, LogImpact.Low,
                $"Round allowance: {Username(user)} is paid {charge.Paid} of {charge.Amount} thalers for {source}, crew {charge.Crew?.ToString() ?? "none"}, {charge.Shares.Count} accounts");
            Tell(charge);
        }

        return charge;
    }

    /// <summary>Takes a part of a charge back, from 0 to 1, for a price that was never paid out.</summary>
    public void Refund(WGAllowanceCharge charge, double part)
    {
        foreach (var (member, share) in charge.Shares)
        {
            var back = (long) (share * Math.Clamp(part, 0.0, 1.0));
            _counts[member] = Math.Max(0, _counts.GetValueOrDefault(member) - back);
            if (charge.Crew is { } id && _crewCounts.TryGetValue(id, out var crew) && crew.Members.TryGetValue(member, out var counted))
                crew.Members[member] = Math.Max(0, counted - back);
        }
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
            return new WGAllowanceCharge(amount, amount, shares, null);

        var crew = SyncCrew(user);
        if (lump && crew != null)
        {
            var members = _crews.CrewInRound(user).Select(member => member.User).ToHashSet();
            members.Add(user);
            foreach (var member in members)
            {
                shares[member] = amount / members.Count;
            }

            shares[user] += amount % members.Count;
        }
        else
        {
            shares[user] = amount;
        }

        var curve = PlayerCurve();
        var paid = shares.Sum(share => curve.Pay(_counts.GetValueOrDefault(share.Key), share.Value));
        if (crew is { } counted)
            paid = Math.Min(paid, CrewCurve(counted.Count).Pay(counted.Count.Total, amount));

        return new WGAllowanceCharge(amount, (int) paid, shares, crew?.Id);
    }

    /// <summary>
    /// The crew a player is in, with the counts its members have now: a new crew starts with the sum of theirs, and whoever
    /// joins brings what they have. Null outside a crew.
    /// </summary>
    private (int Id, CrewCount Count)? SyncCrew(NetUserId user)
    {
        if (_crews.CrewIdOf(user) is not { } id)
            return null;

        if (!_crewCounts.TryGetValue(id, out var crew))
            _crewCounts[id] = crew = new CrewCount();

        foreach (var member in _crews.CrewMembers(user))
        {
            if (_counts.TryGetValue(member, out var count))
                crew.Members[member] = count;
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

    /// <summary>Tells everyone a reduced payment was counted for that they or their crew reached a step, once for each.</summary>
    private void Tell(WGAllowanceCharge charge)
    {
        var own = PlayerCurve();
        foreach (var member in charge.Shares.Keys)
        {
            var count = _counts.GetValueOrDefault(member);
            var step = own.StepAt(count);
            if (step > 0 && _told.Add((member, null, step)))
                Say(member, "wg-allowance-reached", own, step, count);

            if (charge.Crew is not { } id || !_crewCounts.TryGetValue(id, out var crew))
                continue;

            var curve = CrewCurve(crew);
            step = curve.StepAt(crew.Total);
            if (step > 0 && _told.Add((member, id, step)))
                Say(member, "wg-allowance-reached-crew", curve, step, crew.Total);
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
