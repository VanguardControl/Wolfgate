using System.Linq;
using Content.Server._WG.Contracts;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._Mono.CCVar;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Blueprints;
using Content.Shared.Access.Components;
using Content.Shared.Preferences;
using Content.Shared.Research.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Blueprints;

/// <summary>What a hunt costs, who pays, and giving it back when the site is lost.</summary>
public sealed partial class WGBlueprintSystem
{
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private UserDbDataManager _userDb = default!;

    /// <summary>Refunds waiting for the bank or for their player. They outlive the hunt, and the round.</summary>
    private readonly List<OwedRefund> _owedRefunds = new();

    /// <summary>How many refunds are owed, for tests and admin tooling.</summary>
    public int OwedRefunds => _owedRefunds.Count;

    /// <summary>A refund for a character, by any of the names it has had since it paid.</summary>
    private sealed class OwedRefund(NetUserId user, int slot, HashSet<string> names, int amount)
    {
        public readonly NetUserId User = user;
        public readonly int Slot = slot;
        public readonly HashSet<string> Names = names;
        public readonly int Amount = amount;

        /// <summary>Whether the bank has refused it before, so that is only logged once.</summary>
        public bool Refused;

        public override string ToString() => $"{Amount} to {string.Join(" or ", Names)} of user {User}";
    }

    /// <summary>The full fee for a hunt of a tier. A small faction pays a share of it.</summary>
    public int Fee(int tier)
    {
        return Math.Max(0, _cfg.GetCVar(tier switch
        {
            <= 1 => WGBlueprintCVars.FeeRecovered,
            2 => WGBlueprintCVars.FeeLost,
            _ => WGBlueprintCVars.FeeForgotten,
        }));
    }

    /// <summary>The most of a hunt's fee research points may pay.</summary>
    private int PointsLimit(int tier, int fee)
    {
        return WGBlueprintRules.PointsLimit(tier, fee, _cfg.GetCVar(WGBlueprintCVars.PointsShare));
    }

    /// <summary>Whether somebody has set who may use the console.</summary>
    private bool HasAccessSet(EntityUid console, out AccessReaderComponent? reader)
    {
        return TryComp(console, out reader) && reader.Enabled && (reader.AccessLists.Count > 0 || reader.AccessKeys.Count > 0);
    }

    /// <summary>
    /// Whether the console may spend its server's points: those of a server aboard the same ship, or any if the console has
    /// access set, as only people with it start hunts there. An open console can't drain a server many crews share.
    /// </summary>
    public bool PointsUsable(EntityUid console, EntityUid server)
    {
        return HasAccessSet(console, out _)
            || Transform(console).GridUid is { } grid && Transform(server).GridUid == grid && HasComp<ShuttleDeedComponent>(grid);
    }

    /// <summary>
    /// Why somebody may not spend a server's points at a console, as a loc id, or null if they may: the console can't, it is not
    /// for them, or the server is a faction's and they don't hold its access.
    /// </summary>
    public string? SpendRefusal(EntityUid user, EntityUid console, EntityUid server)
    {
        if (!PointsUsable(console, server))
            return "wg-codex-buy-no-access";

        if (!PassesAccess(user, console))
            return "research-console-no-access-popup";

        return HoldsFactionAccess(user, server) ? null : "wg-codex-buy-no-faction";
    }

    /// <summary>Whether the user passes a console's access, without leaving a line in its log.</summary>
    private bool PassesAccess(EntityUid user, EntityUid console)
    {
        if (!TryComp<AccessReaderComponent>(console, out var reader))
            return true;

        var items = _access.FindPotentialAccessItems(user);
        _access.FindStationRecordKeys(user, out var keys, items);
        return _access.IsAllowed(_access.FindAccessTags(user, items), keys, console, reader);
    }

    /// <summary>Whether the user holds the access of a faction the server belongs to; anybody does for an ordinary server.</summary>
    private bool HoldsFactionAccess(EntityUid user, EntityUid server)
    {
        var factions = FactionsOf(server);
        if (factions.Count == 0)
            return true;

        var held = _access.FindAccessTags(user);
        return factions.Any(faction => FactionAccess.TryGetValue(faction, out var level) && held.Contains(level));
    }

    /// <summary>
    /// Whether the user is trusted with what a server's crew does: the console has access set, they pass it, and they are of the
    /// server's faction if it has one.
    /// </summary>
    private bool IsTrusted(EntityUid user, EntityUid console)
    {
        return HasAccessSet(console, out _) && PassesAccess(user, console)
            && TryGetDatabase(console, out var server, out _) && HoldsFactionAccess(user, server);
    }

    /// <summary>Takes the fee from the server's points as far as they may go, the rest from the user's bank account.</summary>
    private bool TryPay(EntityUid console, EntityUid server, EntityUid user, WGBlueprintHunt hunt)
    {
        var points = CompOrNull<ResearchServerComponent>(server)?.Points ?? 0;
        var fee = WGBlueprintRules.Reduced(Fee(hunt.Tier), hunt.CrewShare);
        var fromPoints = SpendRefusal(user, console, server) == null ? Math.Clamp(points, 0, PointsLimit(hunt.Tier, fee)) : 0;
        if (fee > fromPoints)
        {
            using var reason = _ledger.Reason(WGBankLedgerKind.Purchase, Loc.GetString("wg-blueprint-ledger-note"));
            if (!_bank.TryBankWithdraw(user, fee - fromPoints))
                return false;
        }

        if (fromPoints > 0)
            _research.ModifyServerPoints(server, -fromPoints);

        hunt.FromPoints = fromPoints;
        hunt.FromBank = fee - fromPoints;
        hunt.PayerBody = user;
        hunt.PayerName = Name(user);
        if (CompOrNull<ActorComponent>(user)?.PlayerSession.UserId is not { } player)
            return true;

        hunt.PayerUser = player;
        if (_prefs.TryGetCachedPreferences(player, out var prefs)
            && prefs.Characters.GetValueOrDefault(prefs.SelectedCharacterIndex) is HumanoidCharacterProfile profile)
            hunt.PayerCharacter = (prefs.SelectedCharacterIndex, new HashSet<string> { profile.Name });
        return true;
    }

    /// <summary>Gives a share of the fee back where it came from: points to the server, thalers to the character that paid.</summary>
    private void Refund(EntityUid server, WGBlueprintHunt hunt, float share)
    {
        var points = (int) (hunt.FromPoints * share);
        if (points > 0 && !TerminatingOrDeleted(server))
            _research.ModifyServerPoints(server, points);

        var thalers = (int) (hunt.FromBank * share);
        if (thalers <= 0 || hunt.PayerUser is not { } user || hunt.PayerCharacter is not { } character)
            return;

        _owedRefunds.Add(new OwedRefund(user, character.Slot, character.Names, thalers));
        PayRefunds();
    }

    /// <summary>
    /// Whoever paid and was renamed since is still who paid. The old name counts too, as the save may fail and give it back.
    /// </summary>
    private void OnCharacterRenamed(ref WGCharacterRenamedEvent ev)
    {
        var servers = AllEntityQuery<WGBlueprintServerComponent>();
        while (servers.MoveNext(out _, out var state))
        {
            if (state.Hunt is { PayerCharacter: { } payer } hunt && hunt.PayerUser == ev.User && payer.Slot == ev.Slot && payer.Names.Contains(ev.From))
                payer.Names.Add(ev.To);
        }

        foreach (var refund in _owedRefunds)
        {
            if (refund.User == ev.User && refund.Slot == ev.Slot && refund.Names.Contains(ev.From))
                refund.Names.Add(ev.To);
        }
    }

    /// <summary>A character that is gone for good takes what it was owed with it, or a namesake made in its slot would get it.</summary>
    private void OnCharacterDeleted(ref WGCharacterDeletedEvent ev)
    {
        var (user, slot) = (ev.User, ev.Slot);
        var servers = AllEntityQuery<WGBlueprintServerComponent>();
        while (servers.MoveNext(out _, out var state))
        {
            if (state.Hunt is { } hunt && hunt.PayerUser == user && hunt.PayerCharacter?.Slot == slot)
                hunt.PayerCharacter = null;
        }

        var dropped = _owedRefunds.RemoveAll(refund => refund.User == user && refund.Slot == slot);
        if (dropped > 0)
            Log.Info($"{dropped} hunt refunds of user {user} went with the character deleted from slot {slot}.");
    }

    /// <summary>
    /// Pays the refunds that can be paid now. One the bank refuses stays owed, and so does one whose slot is empty, as its
    /// deletion may still fail; one whose slot holds somebody else is dropped.
    /// </summary>
    public void PayRefunds()
    {
        if (_owedRefunds.Count == 0 || !_cfg.GetCVar(MonoCVars.DepositEnabled))
            return;

        foreach (var refund in _owedRefunds.ToArray())
        {
            // Away, still loading, or with another payment being saved: it is tried again.
            if (!_players.TryGetSessionById(refund.User, out var session)
                || !_prefs.TryGetCachedPreferences(refund.User, out var prefs)
                || !_userDb.IsLoadComplete(session)
                || _bank.ViperPaymentPending(refund.User))
                continue;

            if (!prefs.Characters.TryGetValue(refund.Slot, out var character))
                continue;

            // Off the list before the money moves, so nothing the deposit sets off can pay it a second time.
            _owedRefunds.Remove(refund);
            if (character is not HumanoidCharacterProfile profile || !refund.Names.Contains(profile.Name))
            {
                Log.Info($"A hunt's refund of {refund} could not be paid: the character is gone.");
                continue;
            }

            using var reason = _ledger.Reason(WGBankLedgerKind.Refund, Loc.GetString("wg-blueprint-ledger-note"));
            // The body's own deposit keeps the balance it shows in step.
            var paid = prefs.SelectedCharacterIndex == refund.Slot && session.AttachedEntity is { } body && HasComp<BankAccountComponent>(body)
                ? _bank.TryBankDeposit(body, refund.Amount, false)
                : _bank.TryBankDeposit(session, prefs, profile, refund.Amount, out _);
            if (paid)
                continue;

            _owedRefunds.Add(refund);
            if (!refund.Refused)
                Log.Info($"The bank refused a hunt's refund of {refund}. It stays owed.");
            refund.Refused = true;
        }
    }
}
