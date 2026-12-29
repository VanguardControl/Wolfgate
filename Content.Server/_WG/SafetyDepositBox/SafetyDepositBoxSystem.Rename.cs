using System.Linq;
using System.Threading.Tasks;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared._WG.SafetyDepositBox.Events;
using Content.Shared.Database;
using Robust.Shared.Player;

namespace Content.Server._WG.SafetyDepositBox;

/// <summary>Lets an owner name a stored box at the console. A box that is out is named with a hand labeler.</summary>
public sealed partial class SafetyDepositBoxSystem
{
    private async void OnRename(EntityUid uid, SafetyDepositConsoleComponent component, SafetyDepositRenameMessage args)
    {
        if (args.Actor is not { Valid: true } player || !TryComp<ActorComponent>(player, out var actor)
            || Refused((uid, component), player))
            return;

        var userId = actor.PlayerSession.UserId;
        if (!_prefsManager.TryGetCachedPreferences(userId, out var prefs) || !_pendingBoxes.Add(args.BoxId))
            return;

        try
        {
            await RenameBoxAsync((uid, component), player, userId.UserId, prefs.SelectedCharacterIndex, args.BoxId, CleanName(args.Name));
        }
        catch (Exception ex)
        {
            Log.Error($"Failed to rename safety deposit box {args.BoxId}: {ex}");
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-transaction-failed"));
        }
        finally
        {
            _pendingBoxes.Remove(args.BoxId);
        }
    }

    private async Task RenameBoxAsync(
        Entity<SafetyDepositConsoleComponent> console,
        EntityUid player,
        Guid userId,
        int characterIndex,
        Guid boxId,
        string? name)
    {
        var box = await _dbManager.GetSafetyDepositBox(boxId);
        var error = box switch
        {
            null => "safety-deposit-console-error-box-not-found",
            _ when box.OwnerUserId != userId || box.CharacterIndex != characterIndex => "safety-deposit-console-error-not-owner",
            { LastWithdrawn: not null } => "safety-deposit-console-error-already-withdrawn",
            _ => null,
        };

        if (error != null)
        {
            ConsolePopup(player, Loc.GetString(error));
            PlayDenySound(console);
            return;
        }

        if (box!.Nickname == name)
            return;

        await _dbManager.UpdateSafetyDepositBoxNickname(boxId, name);

        _adminLogger.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(player):actor} renamed safety deposit box {boxId} from \"{box.Nickname}\" to \"{name}\"");

        Changed(console, player);
    }

    /// <summary>A name as it is stored: one line, no longer than allowed, or null for the default name.</summary>
    private static string? CleanName(string? name)
    {
        if (name == null)
            return null;

        var clean = string.Concat(name.Where(c => !char.IsControl(c))).Trim();
        if (clean.Length > SafetyDepositRenameMessage.MaxLength)
            clean = clean[..SafetyDepositRenameMessage.MaxLength].TrimEnd();

        return clean.Length == 0 ? null : clean;
    }
}
