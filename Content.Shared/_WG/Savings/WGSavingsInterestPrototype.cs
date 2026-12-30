using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Savings;

/// <summary>
/// How savings grow: a share of the balance, paid at round end to each account that played the round and survived it.
/// </summary>
[Prototype("wgSavingsInterest")]
public sealed partial class WGSavingsInterestPrototype : IPrototype
{
    /// <summary>The one the game uses.</summary>
    public static readonly ProtoId<WGSavingsInterestPrototype> Default = "Default";

    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>What each part of the balance earns, lowest part first. Anything above the last step earns nothing.</summary>
    [DataField(required: true)]
    public List<WGSavingsInterestStep> Steps = new();

    /// <summary>How long the account must have been in the round, from its first spawn, to earn interest.</summary>
    [DataField]
    public TimeSpan MinimumTime = TimeSpan.FromMinutes(30);

    /// <summary>
    /// The most savings can hold. ATM moves, interest, the deposit tax and transfers between players don't take them past
    /// it. A balance already above it stays as it is.
    /// </summary>
    [DataField(required: true)]
    public long MaxBalance;

    /// <summary>What a balance earns in one round, rounded down and stopping at <see cref="MaxBalance"/>.</summary>
    public long InterestOn(long balance)
    {
        var earned = 0.0;
        var from = 0L;
        foreach (var step in Steps)
        {
            if (balance <= from)
                break;

            earned += (Math.Min(balance, step.UpTo) - from) * step.Rate;
            from = step.UpTo;
        }

        // The small addition keeps a whole amount whole when the rate isn't exact in binary.
        return Math.Clamp((long) Math.Floor(earned + 0.000001), 0, Room(balance));
    }

    /// <summary>The most one round can pay.</summary>
    public long MostInterest()
    {
        return Steps.Count == 0 ? 0 : InterestOn(Math.Min(Steps[^1].UpTo, MaxBalance));
    }

    /// <summary>How much more savings can take before <see cref="MaxBalance"/>.</summary>
    public long Room(long balance)
    {
        return Math.Max(0, MaxBalance - Math.Max(0, balance));
    }
}

/// <summary>The share one part of a savings balance earns each round.</summary>
[DataDefinition]
public sealed partial class WGSavingsInterestStep
{
    /// <summary>Where this part of the balance ends. It starts where the step before it ends.</summary>
    [DataField(required: true)]
    public long UpTo;

    /// <summary>Share of this part paid each round, 0.02 for 2%.</summary>
    [DataField(required: true)]
    public double Rate;
}
