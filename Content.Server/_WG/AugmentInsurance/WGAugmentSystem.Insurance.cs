using System.Linq;
using System.Threading.Tasks;
using Content.Server._NF.Bank;
using Content.Server._WG.AugmentInsurance;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._NF.Bank;
using Content.Shared._NF.Bank.BUI;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Bank.Events;
using Content.Shared._WG.AugmentInsurance;
using Content.Shared._WG.Augments;
using Content.Shared.Database;
using Content.Shared.Preferences;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Augments;

/// <summary>
/// Insures the paid-for augments a character spawns with for the round. The fee is taken once they are in its body, so a
/// loss can't be insured after the fact. The profile save that takes a lost copy off the character puts the payout in
/// its bank, so the two are stored together or not at all.
/// Insured hardware sells for its payout less than other hardware and nobody else can keep it, so the payout and the
/// sale together never come to more than uninsured hardware sells for.
/// </summary>
public sealed partial class WGAugmentSystem
{
    [Dependency] private BankSystem _bank = default!;

    /// <summary>What each character has insured this round.</summary>
    private readonly Dictionary<WGAugmentOwner, WGAugmentCover> _cover = new();

    /// <summary>A mark for a character's copy in a body, with what it pays if it is insured.</summary>
    private WGAugmentMark MarkOf(WGAugmentOwner owner, EntityUid body, ProtoId<WGAugmentPrototype> id, byte index)
    {
        return new WGAugmentMark(owner, body, index, _cover.GetValueOrDefault(owner)?.Payout(id) ?? 0);
    }

    /// <summary>Whether marked hardware is insured by another character, or by one that has been paid for it.</summary>
    private static bool InsuredByOther(WGAugmentMark mark, WGAugmentOwner owner)
    {
        return mark.Cover > 0 && mark.Owner != owner;
    }

    /// <summary>
    /// Charges a character that wants insurance for the marked copies it spawned with, and insures them. Copies it has
    /// already insured this round cost nothing more.
    /// </summary>
    private void Insure(EntityUid body, WGAugmentOwner owner)
    {
        if (!_players.TryGetSessionById(owner.User, out var session)
            || _preferences.GetPreferencesOrNull(owner.User) is not { } prefs
            || prefs.Characters.GetValueOrDefault(owner.Slot) is not HumanoidCharacterProfile { AugmentInsurance: true } profile)
            return;

        var marked = new List<(WGAugmentPaidComponent Paid, ProtoId<WGAugmentPrototype> Id)>();
        var query = AllEntityQuery<WGAugmentPaidComponent>();
        while (query.MoveNext(out _, out var paid))
        {
            foreach (var (id, mark) in paid.Augments)
            {
                if (mark.Owner == owner && mark.Body == body)
                    marked.Add((paid, id));
            }
        }

        var feeShare = _cfg.GetCVar(WGAugmentInsuranceCVars.Fee);
        var payoutShare = _cfg.GetCVar(WGAugmentInsuranceCVars.Payout);
        var cover = CoverOf(owner);
        var added = new List<(ProtoId<WGAugmentPrototype> Id, int Payout)>();
        var fee = 0;
        foreach (var copies in marked.GroupBy(m => m.Id))
        {
            if (!_proto.TryIndex(copies.Key, out var augment)
                || WGAugmentInsuranceRules.Payout(augment, payoutShare) is not (> 0 and var payout))
                continue;

            for (var i = cover.Copies(copies.Key); i < copies.Count(); i++)
            {
                added.Add((copies.Key, payout));
                fee += WGAugmentInsuranceRules.Fee(augment, feeShare);
            }
        }

        if (added.Count == 0)
            return;

        // An Ironman's bank account is frozen: no fee can be taken from it.
        if (HasComp<IronmanComponent>(body))
        {
            _chat.DispatchServerMessage(session, Loc.GetString("wg-augment-insurance-ironman"));
            return;
        }

        if (fee > 0 && !_bank.TryBankWithdraw(session, prefs, profile, fee, out _))
        {
            _chat.DispatchServerMessage(session, Loc.GetString("wg-augment-insurance-unpaid",
                ("name", profile.Name), ("fee", BankSystemExtensions.ToSpesoString(fee))));
            return;
        }

        foreach (var (id, payout) in added)
            cover.Add(id, payout);
        foreach (var (paid, id) in marked)
            paid.Augments[id] = paid.Augments[id] with { Cover = cover.Payout(id) };

        _bank.RefreshBalance(body);
        _bank.AddLedgerEntry(SectorBankAccount.Frontier, LedgerEntryType.AugmentInsuranceFees, fee);
        _extractLog.Add(LogType.ATMUsage, LogImpact.Low,
            $"{ToPrettyString(body):player} paid {fee} to insure augments for this round: {string.Join(", ", added.Select(a => a.Id.Id))}");
        _chat.DispatchServerMessage(session, Loc.GetString("wg-augment-insurance-started",
            ("name", profile.Name),
            ("fee", BankSystemExtensions.ToSpesoString(fee)),
            ("payout", BankSystemExtensions.ToSpesoString(added.Sum(a => a.Payout)))));
    }

    /// <summary>
    /// Pays for an insured copy its owner gives up in the creator once its hardware is out of reach. What it pays goes
    /// in the save being settled.
    /// </summary>
    public int ClaimScrapped(NetUserId user, int slot, ProtoId<WGAugmentPrototype> id, string name)
    {
        var owner = new WGAugmentOwner(user, slot);
        if (_cover.GetValueOrDefault(owner) is not { } cover || cover.Payout(id) is not (> 0 and var payout))
            return 0;

        cover.Drop(id);
        ReportClaim(owner, name, new WGAugmentClaim(cover, payout, new Dictionary<ProtoId<WGAugmentPrototype>, int> { [id] = 1 }));
        return payout;
    }

    /// <summary>Waits for a contract payment being saved to a player's bank, so a balance read next is the current one.</summary>
    private async Task BankSettled(NetUserId user)
    {
        while (_bank.PendingViperPayment(user) is { } payment)
            await payment;
    }

    /// <summary>
    /// Saves a profile with a claim's payout, on the balance its slot has now, and reports the payout once it is saved.
    /// Throws if it isn't, so the caller can insure the copies again.
    /// </summary>
    private async Task SaveClaim(WGAugmentOwner owner, HumanoidCharacterProfile profile, WGAugmentClaim claim)
    {
        await BankSettled(owner.User);
        var before = _preferences.GetPreferencesOrNull(owner.User);
        if (before?.Characters.GetValueOrDefault(owner.Slot) is not HumanoidCharacterProfile current)
            throw new InvalidOperationException($"User {owner.User} left before slot {owner.Slot} was paid its insurance.");

        var save = _preferences.SetProfile(owner.User, owner.Slot, claim.AddTo(profile.WithBankBalance(current.BankBalance)));

        // A save for a player who is still reconnecting is refused without an error, and leaves their profiles as they were.
        var refused = ReferenceEquals(before, _preferences.GetPreferencesOrNull(owner.User));
        await save;
        if (refused)
            throw new InvalidOperationException($"User {owner.User} was still loading when slot {owner.Slot} was to be paid its insurance.");

        ReportClaim(owner, profile.Name, claim);
    }

    /// <summary>What a character has insured this round.</summary>
    internal WGAugmentCover CoverOf(WGAugmentOwner owner) => _cover.GetOrNew(owner);

    /// <summary>Ends the cover of a deleted character, so one made in its slot has to pay for its own.</summary>
    public void ForgetCover(NetUserId user, int slot) => _cover.Remove(new WGAugmentOwner(user, slot));

    /// <summary>Puts a payout in the ledger and the admin log, and tells the player if they are online.</summary>
    private void ReportClaim(WGAugmentOwner owner, string name, WGAugmentClaim claim)
    {
        var names = string.Join(", ", claim.Copies.Keys.Select(id =>
            _proto.TryIndex(id, out var augment) ? WGAugmentRules.Name(augment, _proto) : id.Id));
        _bank.AddLedgerEntry(SectorBankAccount.Frontier, LedgerEntryType.AugmentInsurancePayouts, claim.Payout);
        _extractLog.Add(LogType.ATMUsage, LogImpact.Medium,
            $"{name} (user {owner.User}, slot {owner.Slot}) was paid {claim.Payout} insurance for lost augments: {names}");
        if (_players.TryGetSessionById(owner.User, out var session))
        {
            _chat.DispatchServerMessage(session, Loc.GetString("wg-augment-insurance-paid",
                ("name", name), ("payout", BankSystemExtensions.ToSpesoString(claim.Payout)), ("augments", names)));
        }
    }

    /// <summary>Brings the bank shown in the round in step with a payout to the character being played.</summary>
    private void RefreshPaid(ICommonSession session, int slot)
    {
        if (_preferences.GetPreferencesOrNull(session.UserId) is not { SelectedCharacter: HumanoidCharacterProfile current } prefs
            || prefs.SelectedCharacterIndex != slot)
            return;

        if (session.AttachedEntity is { } body)
            _bank.RefreshBalance(body);
        RaiseLocalEvent(new BalanceChangedEvent(session, current.BankBalance));
    }
}
