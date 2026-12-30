using System.Globalization;
using System.Linq;
using Content.Server._WG.BankLedger;
using Content.Server._WG.Contracts;
using Content.Server._WG.RoundSetup;
using Content.Server.Administration.Logs;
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

namespace Content.Server._WG.RoundAllowance;

/// <summary>
/// The round allowance: how much an account makes in a round from the biggest sources, and, once
/// <see cref="WGAllowanceCVars.Enforced"/> is on, the most it is paid from them. The counts go by account, never by body,
/// character or crew, so nothing a player does resets them.
/// </summary>
public sealed partial class WGAllowanceSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private WGRoundSetupSystem _crews = default!;

    private readonly Dictionary<NetUserId, WGAllowanceAccount> _accounts = new();

    /// <summary>The players told this round that they reached their limit.</summary>
    private readonly HashSet<NetUserId> _told = new();

    public override void Initialize()
    {
        base.Initialize();
        // The round's books are written from these counts, and unfinished stories are paid as it ends.
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Reset(), after: [typeof(WGEconomyDumpSystem), typeof(WGContractSystem)]);
    }

    /// <summary>What each account made this round, before any reduction.</summary>
    public IReadOnlyDictionary<NetUserId, WGAllowanceAccount> Accounts => _accounts;

    /// <summary>Whether pay past the limit is held back. Off, it is only counted.</summary>
    public bool Enforced => _cfg.GetCVar(WGAllowanceCVars.Enforced);

    /// <summary>Forgets every count, as a new round does.</summary>
    public void Reset()
    {
        _accounts.Clear();
        _told.Clear();
    }

    /// <summary>Whether payments of a source count toward the allowance.</summary>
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

    /// <summary>What an account made from the counted sources this round.</summary>
    public long Counted(NetUserId user) => _accounts.GetValueOrDefault(user)?.Counted ?? 0;

    /// <summary>
    /// The most an account is paid from the counted sources in a round: the limit, and what its player spent on refits and
    /// repairs up to a maximum. Null without a limit.
    /// </summary>
    public long? Limit(NetUserId user)
    {
        var limit = _cfg.GetCVar(WGAllowanceCVars.PlayerLimit);
        if (limit <= 0)
            return null;

        return limit + Math.Clamp(_accounts.GetValueOrDefault(user)?.ShipCosts ?? 0, 0, Math.Max(0, _cfg.GetCVar(WGAllowanceCVars.ShipCostsMax)));
    }

    /// <summary>Notes what a player paid for work on a ship, or with a negative amount what they were refunded.</summary>
    public void AddShipCosts(NetUserId user, int amount)
    {
        Account(user).ShipCosts += amount;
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

        return Plan(source, user, already + amount, lump).Paid - Plan(source, user, already, lump).Paid;
    }

    /// <summary>
    /// Counts an amount and returns how much of it is paid, and tells whoever gets less for the first time. Call it once the
    /// money is on its way, as nothing takes it back. A payment made bit by bit is charged that way, with
    /// <paramref name="log"/> off, and logs its sum itself.
    /// </summary>
    public WGAllowanceCharge Charge(WGAllowanceSource source, NetUserId user, int amount, bool lump = false, bool log = true)
    {
        var charge = Plan(source, user, amount, lump);
        foreach (var (member, share) in charge.Shares)
        {
            var account = Account(member);
            account.Counted += share;
            account.Sources[source] = account.Sources.GetValueOrDefault(source) + share;
        }

        if (charge.Paid >= charge.Amount)
            return charge;

        if (log)
        {
            _adminLog.Add(LogType.Action, LogImpact.Low,
                $"Round allowance: {Username(user)} is paid {charge.Paid} of {charge.Amount} thalers for {source}, {charge.Shares.Count} accounts");
        }

        foreach (var member in charge.Shares.Keys)
        {
            if (Limit(member) is { } limit && Counted(member) > limit && _told.Add(member))
                Tell(member, limit);
        }

        return charge;
    }

    /// <summary>Where a player stands, or null while nothing is held back.</summary>
    public WGAllowanceView? View(NetUserId user)
    {
        if (!Enforced || Limit(user) is not { } limit || !Enum.GetValues<WGAllowanceSource>().Any(Counts))
            return null;

        return new WGAllowanceView(limit, Math.Max(0, limit - Counted(user)));
    }

    /// <summary>Works out a payment without counting it.</summary>
    private WGAllowanceCharge Plan(WGAllowanceSource source, NetUserId user, int amount, bool lump)
    {
        var shares = new Dictionary<NetUserId, int>();
        if (amount <= 0 || !Counts(source))
            return new WGAllowanceCharge(amount, amount, shares);

        if (lump)
        {
            var members = Present(user);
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

        if (!Enforced)
            return new WGAllowanceCharge(amount, amount, shares);

        var paid = shares.Sum(share => Limit(share.Key) is { } limit
            ? Math.Min(share.Value, Math.Max(0, limit - Counted(share.Key)))
            : share.Value);
        return new WGAllowanceCharge(amount, (int) paid, shares);
    }

    /// <summary>
    /// The members of a player's crew a lump of cash is for: connected, and alive or in crit in the round. A clone or a
    /// cyborg is still the member it was. Empty outside a crew.
    /// </summary>
    private HashSet<NetUserId> Present(NetUserId user)
    {
        var present = new HashSet<NetUserId>();
        if (_crews.CrewIdOf(user) == null)
            return present;

        foreach (var (member, body) in _crews.CrewCharacters(user))
        {
            if (_players.TryGetSessionById(member, out var session) && session.Status == SessionStatus.InGame
                && !HasComp<GhostComponent>(body) && !_mobs.IsDead(body))
                present.Add(member);
        }

        return present;
    }

    private WGAllowanceAccount Account(NetUserId user)
    {
        if (!_accounts.TryGetValue(user, out var account))
            _accounts[user] = account = new WGAllowanceAccount();
        return account;
    }

    private void Tell(NetUserId user, long limit)
    {
        if (!_players.TryGetSessionById(user, out var session) || session.Status == SessionStatus.Disconnected)
            return;

        var sources = string.Join(", ", Enum.GetValues<WGAllowanceSource>().Where(Counts)
            .Select(source => Loc.GetString($"wg-allowance-source-{source.ToString().ToLowerInvariant()}")));
        _chat.DispatchServerMessage(session, Loc.GetString("wg-allowance-reached",
            ("limit", limit.ToString("N0", CultureInfo.InvariantCulture)), ("sources", sources)));
    }

    private string Username(NetUserId user)
    {
        return _players.TryGetSessionById(user, out var session) ? session.Name : user.ToString();
    }
}
