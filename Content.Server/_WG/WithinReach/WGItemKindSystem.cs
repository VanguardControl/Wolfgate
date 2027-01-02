using Content.Server.Nutrition.Components;
using Content.Server.Power.Components;
using Content.Shared._WG.WithinReach;
using Content.Shared.Item;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.WithinReach;

/// <summary>Knows the server's components, and tells each client that asks what they say of the items.</summary>
public sealed partial class WGItemKindSystem : SharedWGItemKindSystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>The least time between two answers to one player. A client asks once for each connection.</summary>
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(5);

    private readonly Dictionary<NetUserId, TimeSpan> _answered = new();
    private WGItemFactsEvent? _answer;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGItemFactsRequestEvent>(OnRequest);
    }

    protected override void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        base.OnPrototypesReloaded(args);
        if (_answer == null || !args.WasModified<EntityPrototype>())
            return;

        // Clients that have the old answer don't ask again.
        _answer = MakeAnswer();
        RaiseNetworkEvent(_answer);
    }

    protected override void EnsureKnown()
    {
        if (!Known)
            Read(int.MaxValue);
    }

    protected override WGItemFacts FactsOf(EntityPrototype prototype)
    {
        var facts = WGItemFacts.None;
        if (TryGet<FoodComponent>(prototype, out var food) && !food.RequiresSpecialDigestion)
            facts |= WGItemFacts.Food;
        if (Has<CablePlacerComponent>(prototype))
            facts |= WGItemFacts.Cable;

        return facts;
    }

    private void OnRequest(WGItemFactsRequestEvent msg, EntitySessionEventArgs args)
    {
        var now = _timing.RealTime;
        if (_answered.TryGetValue(args.SenderSession.UserId, out var last) && now < last + Cooldown)
            return;

        _answered[args.SenderSession.UserId] = now;
        RaiseNetworkEvent(_answer ??= MakeAnswer(), args.SenderSession);
    }

    private WGItemFactsEvent MakeAnswer()
    {
        var facts = new Dictionary<string, WGItemFacts>();
        foreach (var prototype in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (Has<ItemComponent>(prototype) && FactsOf(prototype) is var known and not WGItemFacts.None)
                facts[prototype.ID] = known;
        }

        return new WGItemFactsEvent(facts);
    }
}
