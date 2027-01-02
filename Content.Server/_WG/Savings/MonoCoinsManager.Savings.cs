using System.Threading.Tasks;
using Content.Shared._WG.Savings;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._Mono.MonoCoins;

public sealed partial class MonoCoinsManager
{
    [Dependency] private IPrototypeManager _wgPrototype = default!;

    /// <summary>Money on its way to each account, which already takes up room in its savings.</summary>
    private readonly Dictionary<NetUserId, long> _incoming = new();

    /// <summary>What takes up room in an account's savings besides the money it can spend: holds, and money on its way.</summary>
    internal long SavingsSetAside(NetUserId user) => SavingsHold(user) + _incoming.GetValueOrDefault(user);

    /// <summary>
    /// Keeps room in an account's savings for money on its way, until <see cref="ReleaseSavings"/>. When it doesn't fit,
    /// nothing is kept and the room there is comes back; zero while savings are at or above the limit.
    /// </summary>
    internal async Task<long?> ReserveSavingsAsync(NetUserId user, long amount)
    {
        // Nothing may wait between reading the room and taking it.
        var savings = await GetMonoCoinsBalanceAsync(user);
        if (_wgPrototype.TryIndex(WGSavingsInterestPrototype.Default, out var limits)
            && limits.Room(savings + SavingsSetAside(user)) is var room && amount > room)
            return room;

        _incoming[user] = _incoming.GetValueOrDefault(user) + amount;
        return null;
    }

    /// <summary>Gives back room kept by <see cref="ReserveSavingsAsync"/>, once the money is there or isn't coming.</summary>
    internal void ReleaseSavings(NetUserId user, long amount)
    {
        var left = _incoming.GetValueOrDefault(user) - amount;
        if (left > 0)
            _incoming[user] = left;
        else
            _incoming.Remove(user);
    }
}
