using System.Diagnostics.CodeAnalysis;
using Content.Server.Preferences.Managers;
using Content.Shared._NF.Bank.Components;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server._WG.Savings;

/// <summary>
/// Counts the time a new character is played, in whole steps spent in one living body.
/// </summary>
public sealed partial class WGSavingsSystem
{
    [Dependency] private IServerPreferencesManager _prefs = default!;

    /// <summary>How many minutes one step counts.</summary>
    private const int StepMinutes = 5;

    private TimeSpan _nextStep;

    /// <summary>The body each player was in at the last step.</summary>
    private Dictionary<NetUserId, EntityUid> _playing = new();

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextStep)
            return;

        _nextStep = _timing.CurTime + TimeSpan.FromMinutes(StepMinutes);
        CountPlay();
    }

    /// <summary>Gives a step of play to every new character that is in the same living body as at the last step.</summary>
    public void CountPlay()
    {
        var playing = new Dictionary<NetUserId, EntityUid>();
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } body || !HasComp<BankAccountComponent>(body) || _mobState.IsDead(body))
                continue;

            var user = session.UserId;
            playing[user] = body;
            if (!_playing.TryGetValue(user, out var before) || before != body)
                continue;

            // A payment being saved would be undone by a save of the character as it is now.
            if (_bank.ViperPaymentPending(user) || !TryGetCharacter(user, out var slot, out var profile) || !WGStartingMoney.IsMarked(profile))
                continue;

            SaveCharacter(user, slot, WGStartingMoney.Play(profile, StepMinutes));
        }

        _playing = playing;
    }

    private bool TryGetCharacter(NetUserId user, out int slot, [NotNullWhen(true)] out HumanoidCharacterProfile? profile)
    {
        slot = 0;
        profile = null;
        if (!_prefs.TryGetCachedPreferences(user, out var prefs))
            return false;

        slot = prefs.SelectedCharacterIndex;
        profile = prefs.SelectedCharacter as HumanoidCharacterProfile;
        return profile != null;
    }

    private async void SaveCharacter(NetUserId user, int slot, HumanoidCharacterProfile profile)
    {
        try
        {
            await _prefs.SetProfile(user, slot, profile);
        }
        catch (Exception e)
        {
            Log.Error($"Saving the play time of a new character of {user} failed: {e}");
        }
    }
}
