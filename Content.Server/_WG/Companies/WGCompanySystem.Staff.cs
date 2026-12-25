using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Companies;
using Content.Shared.Preferences;
using Robust.Shared.Player;

namespace Content.Server._WG.Companies;

/// <summary>What a staff action on a company came to.</summary>
public enum WGCompanyStaffOutcome : byte
{
    Done, Loading, Missing, Invalid, NotMember, Overdraw, Unpaid, HasBalance,
}

/// <summary>One member's share of a staff payout.</summary>
public readonly record struct WGCompanyStaffPayout(int ProfileId, int Amount);

/// <summary>A share as it went: <paramref name="Paid"/> is false when the bank refused it and it stayed in the account.</summary>
public sealed record WGCompanyStaffPaid(int ProfileId, string Name, int Amount, bool Paid);

public sealed partial class WGCompanySystem
{
    /// <summary>Staff payouts still going out; a reload waits for them.</summary>
    private int _staffPayouts;

    /// <summary>Whether staff have locked the company.</summary>
    public bool? IsFrozen(int id) => _companies.TryGetValue(id, out var company) ? company.Frozen : null;

    /// <summary>
    /// Locks or unlocks a company: while locked no money moves and members can't change, join or disband it. A lock's
    /// reason is shown to its members.
    /// </summary>
    public async Task<WGCompanyStaffOutcome> StaffLock(int id, bool locked, string reason, string staff)
    {
        if (!Loaded)
            return WGCompanyStaffOutcome.Loading;
        if (locked && !WGCompanyPolicy.TryNormalizeNotice(reason, out reason))
            return WGCompanyStaffOutcome.Invalid;
        if (!SetFrozen(id, locked))
            return WGCompanyStaffOutcome.Missing;
        var name = _companies[id].Name;
        LogStaff(staff, $"{(locked ? "locked" : "unlocked")} company {name} ({id}){(locked ? $": {reason}" : "")}");
        if (!locked)
        {
            TellMembers(id, Loc.GetString("wg-company-unlocked-message", ("company", name)));
            return WGCompanyStaffOutcome.Done;
        }
        TellMembers(id, Loc.GetString("wg-company-locked-message", ("company", name), ("reason", reason)));
        return await AddNotice(id, WGCompanyNoticeKind.Lock, reason, staff);
    }

    /// <summary>Warns a company: online members are told now, and it stays in the Company window until the owner acknowledges it.</summary>
    public async Task<WGCompanyStaffOutcome> StaffWarn(int id, string text, string staff)
    {
        if (!Loaded)
            return WGCompanyStaffOutcome.Loading;
        if (!WGCompanyPolicy.TryNormalizeNotice(text, out text))
            return WGCompanyStaffOutcome.Invalid;
        if (!_companies.TryGetValue(id, out var company))
            return WGCompanyStaffOutcome.Missing;
        var outcome = await AddNotice(id, WGCompanyNoticeKind.Warning, text, staff);
        if (outcome != WGCompanyStaffOutcome.Done)
            return outcome;
        LogStaff(staff, $"warned company {company.Name} ({id}): {text}");
        TellMembers(id, Loc.GetString("wg-company-warned-message", ("company", company.Name), ("text", text)));
        return outcome;
    }

    /// <summary>
    /// Pays members from the account, online or not, and takes <paramref name="remove"/> out of the game. Works while
    /// locked. A share the bank refuses goes back to the account.
    /// </summary>
    public async Task<(WGCompanyStaffOutcome Outcome, List<WGCompanyStaffPaid> Paid)> StaffDisburse(int id,
        IReadOnlyList<WGCompanyStaffPayout> payouts, long remove, string reason, string staff)
    {
        var paid = new List<WGCompanyStaffPaid>();
        if (!Loaded)
            return (WGCompanyStaffOutcome.Loading, paid);
        if (!_companies.TryGetValue(id, out var company))
            return (WGCompanyStaffOutcome.Missing, paid);
        if (remove < 0 || payouts.Count == 0 && remove == 0 || payouts.Any(payout => payout.Amount <= 0) ||
            payouts.Select(payout => payout.ProfileId).Distinct().Count() != payouts.Count ||
            !WGCompanyPolicy.TryNormalizeNotice(reason, out reason))
            return (WGCompanyStaffOutcome.Invalid, paid);
        if (payouts.Any(payout => !company.Members.ContainsKey(payout.ProfileId)))
            return (WGCompanyStaffOutcome.NotMember, paid);
        // Compared this way round, so a huge amount to remove can't overflow the sum.
        if (remove > company.Balance || payouts.Sum(payout => (long) payout.Amount) > company.Balance - remove)
            return (WGCompanyStaffOutcome.Overdraw, paid);

        var actor = Loc.GetString("wg-company-staff-actor");
        _staffPayouts++;
        try
        {
            if (remove > 0)
            {
                Transact(company, WGCompanyLedgerKind.AdminAdjust, -remove, null, actor, reason, ignoreFrozen: true);
                LogStaff(staff, $"removed {remove} from company {company.Name} ({id}): {reason}");
                await SettleWrites();
            }
            foreach (var payout in payouts)
            {
                // Gone since the last share was paid: a member who left, or a company disbanded meanwhile.
                if (!company.Members.TryGetValue(payout.ProfileId, out var member) || _companies.GetValueOrDefault(id) != company ||
                    !Transact(company, WGCompanyLedgerKind.Payment, -payout.Amount, null, actor, $"{member.Name}: {reason}", ignoreFrozen: true))
                {
                    paid.Add(new WGCompanyStaffPaid(payout.ProfileId, string.Empty, payout.Amount, false));
                    continue;
                }
                var landed = false;
                try
                {
                    landed = await StaffPay(company, member, payout.Amount);
                }
                catch (Exception e)
                {
                    _log.Error($"Could not pay {payout.Amount} from company {id} to profile {payout.ProfileId}: {e}");
                }
                if (!landed)
                {
                    Transact(company, WGCompanyLedgerKind.Payment, payout.Amount, null, actor,
                        Loc.GetString("wg-company-payroll-returned-note"), ignoreFrozen: true);
                }
                else if (_players.TryGetSessionById(member.User, out var session))
                {
                    _chat.DispatchServerMessage(session, Loc.GetString("wg-company-staff-paid-message", ("company", company.Name),
                        ("amount", payout.Amount), ("name", member.Name), ("reason", reason)));
                }
                LogStaff(staff, $"{(landed ? "paid" : "could not pay")} {payout.Amount} from company {company.Name} ({id}) to {member.Name} ({member.User}): {reason}");
                paid.Add(new WGCompanyStaffPaid(payout.ProfileId, member.Name, payout.Amount, landed));
                await SettleWrites();
            }
        }
        finally
        {
            _staffPayouts--;
        }
        Touch(company);
        return (paid.All(share => share.Paid) ? WGCompanyStaffOutcome.Done : WGCompanyStaffOutcome.Unpaid, paid);
    }

    /// <summary>Deletes a company. One with money left is refused unless <paramref name="forfeit"/> says to delete that too.</summary>
    public async Task<WGCompanyStaffOutcome> StaffDisband(int id, bool forfeit, string reason, string staff)
    {
        if (!Loaded || _staffPayouts > 0)
            return WGCompanyStaffOutcome.Loading;
        if (!WGCompanyPolicy.TryNormalizeNotice(reason, out reason))
            return WGCompanyStaffOutcome.Invalid;
        if (!_companies.TryGetValue(id, out var company))
            return WGCompanyStaffOutcome.Missing;
        if (company.Balance > 0 && !forfeit)
            return WGCompanyStaffOutcome.HasBalance;
        LogStaff(staff, $"deleted company {company.Name} ({id}) with a balance of {company.Balance}: {reason}");
        TellMembers(id, Loc.GetString("wg-company-deleted-message", ("company", company.Name), ("reason", reason)));
        AdminDisband(id);
        await SettleWrites();
        return WGCompanyStaffOutcome.Done;
    }

    /// <summary>Deposits into a member's bank, through their session or straight to their saved character.</summary>
    private async Task<bool> StaffPay(Company company, Member member, int amount)
    {
        // The slot may hold another character by now, when the member's own was deleted this round.
        var ids = await _db.GetProfileIdsAsync(member.User.UserId);
        if (!ids.TryGetValue(member.Slot, out var current) || current != member.Profile)
            return false;
        if (!_players.TryGetSessionById(member.User, out _))
        {
            if (await _db.GetPlayerPreferencesAsync(member.User, default) is not { } stored)
                return false;
            // They may have connected during that read; the session then holds the balance.
            if (!_players.TryGetSessionById(member.User, out _))
            {
                if (_preferences.TryGetCachedPreferences(member.User, out var cached))
                    stored = cached;
                if (stored.Characters.GetValueOrDefault(member.Slot) is not HumanoidCharacterProfile offline)
                    return false;
                Task<bool> deposit;
                using (_bankLedger.Reason(WGBankLedgerKind.Company, company.Name))
                    deposit = _bank.TryBankDepositOffline(member.User, stored, offline, amount);
                return await deposit;
            }
        }
        // Refused while their characters are still loading, which would overwrite it.
        if (!_players.TryGetSessionById(member.User, out var session) || _preferences.GetPreferencesOrNull(member.User) is not { } prefs ||
            prefs.Characters.GetValueOrDefault(member.Slot) is not HumanoidCharacterProfile profile)
            return false;
        using var ledgerReason = _bankLedger.Reason(WGBankLedgerKind.Company, company.Name);
        return prefs.SelectedCharacterIndex == member.Slot && session.AttachedEntity is { } body && HasComp<BankAccountComponent>(body)
            ? _bank.TryBankDeposit(body, amount, false)
            : _bank.TryBankDeposit(session, prefs, profile, amount, out _);
    }

    /// <summary>Waits for the writes started so far, so each balance is saved before the next.</summary>
    private Task SettleWrites() => Task.WhenAll(_pendingWrites.ToArray());

    private async Task<WGCompanyStaffOutcome> AddNotice(int id, WGCompanyNoticeKind kind, string text, string staff)
    {
        var notice = new WolfgateCompanyNotice
        {
            CompanyId = id, Kind = (int) kind, Time = DateTime.UtcNow, Text = text, Staff = staff.Length > 64 ? staff[..64] : staff,
        };
        notice.Id = await _db.AddCompanyNoticeAsync(notice);
        if (!_companies.TryGetValue(id, out var company))
            return WGCompanyStaffOutcome.Missing;
        // A reload during the save has read it already.
        if (company.Notices.All(shown => shown.Id != notice.Id))
            company.Notices.Insert(0, notice);
        Touch(company);
        return WGCompanyStaffOutcome.Done;
    }

    private string? AcknowledgeNotice(Company company, int id)
    {
        if (company.Notices.FirstOrDefault(row => row.Id == id) is not { AcknowledgedAt: null } notice)
            return "wg-company-error-denied";
        notice.AcknowledgedAt = DateTime.UtcNow;
        Track(_db.AcknowledgeCompanyNoticeAsync(id, notice.AcknowledgedAt.Value));
        return null;
    }

    /// <summary>What members see: warnings the owner hasn't acknowledged, and why the company is locked.</summary>
    private static WGCompanyNotice[] ShownNotices(Company company)
    {
        var reason = company.Frozen ? company.Notices.FirstOrDefault(notice => notice.Kind == (int) WGCompanyNoticeKind.Lock) : null;
        return company.Notices
            .Where(notice => notice == reason || notice.Kind == (int) WGCompanyNoticeKind.Warning && notice.AcknowledgedAt == null)
            .Select(notice => new WGCompanyNotice(notice.Id, (WGCompanyNoticeKind) notice.Kind, notice.Time, notice.Text))
            .ToArray();
    }

    /// <summary>
    /// Whether a lock stops a request. Members may still leave, look and join the round; nothing may change the
    /// company, and the last member can't disband it by leaving.
    /// </summary>
    private static bool LockRefuses(WGCompanyAction action, Company? own, Company? target) => action switch
    {
        WGCompanyAction.AcceptInvite or WGCompanyAction.Apply or WGCompanyAction.JoinOpen => target is { Frozen: true },
        WGCompanyAction.Leave => own is { Frozen: true, Members.Count: <= 1 },
        WGCompanyAction.Create or WGCompanyAction.DeclineInvite or WGCompanyAction.CancelApplication or WGCompanyAction.RequestProfile or
            WGCompanyAction.JoinAsRank or WGCompanyAction.AcknowledgeNotice => false,
        _ => own is { Frozen: true },
    };

    /// <summary>Reads a joining player's profile ids, then reminds an owner of warnings they haven't acknowledged.</summary>
    private async Task RefreshAndRemind(ICommonSession session)
    {
        await RefreshProfileIds(session.UserId);
        if (!Loaded)
            return;
        foreach (var company in _companies.Values.ToArray())
        {
            if (!company.Members.TryGetValue(company.Owner, out var owner) || owner.User != session.UserId)
                continue;
            foreach (var notice in ShownNotices(company))
            {
                if (notice.Kind == WGCompanyNoticeKind.Warning)
                    _chat.DispatchServerMessage(session, Loc.GetString("wg-company-warned-message", ("company", company.Name), ("text", notice.Text)));
            }
        }
    }

    private void TellMembers(int id, string message)
    {
        if (!_companies.TryGetValue(id, out var company))
            return;
        foreach (var user in company.Members.Values.Select(member => member.User).Distinct())
        {
            if (_players.TryGetSessionById(user, out var session))
                _chat.DispatchServerMessage(session, message);
        }
    }

    private void LogStaff(string staff, string what) =>
        _adminLog.Add(Shared.Database.LogType.AdminCommands, Shared.Database.LogImpact.Medium, $"{staff} {what}");
}
