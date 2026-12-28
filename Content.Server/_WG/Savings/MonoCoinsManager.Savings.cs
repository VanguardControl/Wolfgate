using System.Threading.Tasks;
using Content.Shared._WG.Savings;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._Mono.MonoCoins;

public sealed partial class MonoCoinsManager
{
    [Dependency] private IPrototypeManager _wgPrototype = default!;

    /// <summary>Everything in an account's savings, money on hold included.</summary>
    internal async Task<long> TotalSavingsAsync(NetUserId user)
    {
        return await GetMonoCoinsBalanceAsync(user) + SavingsHold(user);
    }

    /// <summary>How much more an account's savings can take. Zero while they are at or above the limit.</summary>
    internal async Task<long> SavingsRoomAsync(NetUserId user)
    {
        var total = await TotalSavingsAsync(user);
        return _wgPrototype.TryIndex(WGSavingsInterestPrototype.Default, out var limits) ? limits.Room(total) : long.MaxValue;
    }
}
