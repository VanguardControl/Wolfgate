using System.Linq;
using Content.Shared._WG.Proteans;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Which characters are in the round, whose bonded suits can't be sold. A character counts from the moment it spawns until
/// the round restarts, whatever becomes of it: dead, ghosted, in cryo, disconnected or back in the lobby, its harness can
/// still be worn or taken, and the scoreboard is where it is saved or handed over. Each player is told their own.
/// </summary>
public sealed partial class WGBondedSuitSystem
{
    private readonly HashSet<WGBondedSuitOwner> _inRound = new();

    private void InitializeInRound()
    {
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    /// <summary>Whether a character has been in this round, so its bonded suit and plates can't be sold yet.</summary>
    public bool InRound(WGBondedSuitOwner owner)
    {
        return _inRound.Contains(owner);
    }

    private void MarkInRound(WGBondedSuitOwner owner)
    {
        if (_inRound.Add(owner))
            SendInRound(owner.User);
    }

    private void ClearInRound()
    {
        var users = _inRound.Select(owner => owner.User).Distinct().ToList();
        _inRound.Clear();
        foreach (var user in users)
        {
            SendInRound(user);
        }
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame && _inRound.Any(owner => owner.User == args.Session.UserId))
            SendInRound(args.Session.UserId);
    }

    private void SendInRound(NetUserId user)
    {
        if (!_players.TryGetSessionById(user, out var session))
            return;

        var slots = _inRound.Where(owner => owner.User == user).Select(owner => owner.Slot).ToList();
        RaiseNetworkEvent(new WGBondedSuitInRoundEvent(slots), session.Channel);
    }
}
