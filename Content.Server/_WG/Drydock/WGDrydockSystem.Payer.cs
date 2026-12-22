using Content.Shared._NF.Bank.Components;
using Content.Shared.Preferences;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Whose money a drydock job is: a character's, not the body's they paid from, which another player may take over, nor
/// whichever character the player plays by then.
/// </summary>
public sealed partial class WGDrydockSystem
{
    /// <summary>The player in a body, or null.</summary>
    private NetUserId? PlayerOf(EntityUid? body)
    {
        return CompOrNull<ActorComponent>(body)?.PlayerSession.UserId;
    }

    /// <summary>The character a player's payments come from now, or null.</summary>
    public (int Slot, string Name)? CharacterOf(NetUserId? user)
    {
        return user is { } id
            && _prefs.TryGetCachedPreferences(id, out var prefs)
            && prefs.Characters.GetValueOrDefault(prefs.SelectedCharacterIndex) is HumanoidCharacterProfile profile
            ? (prefs.SelectedCharacterIndex, profile.Name)
            : null;
    }

    /// <summary>The body a booking is charged to: the borg its AI has gone out in, else the one that booked.</summary>
    private EntityUid PayingBody(WGDrydockBookingComponent booking)
    {
        return booking.PayerUser != null
            && CompOrNull<StationAiHeldComponent>(booking.Payer)?.CurrentConnectedEntity is { } borg
            && PlayerOf(borg) == booking.PayerUser
                ? borg
                : booking.Payer;
    }

    /// <summary>
    /// Banks a refund to the character that paid, whatever its player is doing now. It is lost if that character is gone
    /// or its player is offline.
    /// </summary>
    public void RefundPayer(WGDrydockJobComponent job, int amount)
    {
        if (job.PayerUser is not { } user
            || job.PayerCharacter is not { } paid
            || !_player.TryGetSessionById(user, out var session)
            || !_prefs.TryGetCachedPreferences(user, out var prefs)
            || !prefs.Characters.TryGetValue(paid.Slot, out var character)
            || character is not HumanoidCharacterProfile profile
            || profile.Name != paid.Name)
            return;

        // The body's own deposit keeps the balance it shows in step.
        if (prefs.SelectedCharacterIndex == paid.Slot && session.AttachedEntity is { } body && HasComp<BankAccountComponent>(body))
        {
            _bank.TryBankDeposit(body, amount, false);
            return;
        }

        var played = prefs.SelectedCharacterIndex;
        if (!_bank.TryBankDeposit(session, prefs, profile, amount, out _) || played == paid.Slot)
            return;

        // The deposit selects the slot it goes into, and every other payment goes by the selected one: put that back.
        if (_prefs.GetPreferencesOrNull(user)?.Characters.GetValueOrDefault(played) is not { } current)
            return;

        _ = _prefs.SetProfile(user, played, current);
        _prefs.ResendPreferences(user);
    }
}