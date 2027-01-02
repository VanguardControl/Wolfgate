using Content.Shared._WG.WithinReach;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.WithinReach;

/// <summary>Sorts items as the server does, once it has said what this client can't know.</summary>
public sealed partial class WGItemKindSystem : SharedWGItemKindSystem
{
    private Dictionary<string, WGItemFacts>? _facts;
    private bool _asked;

    protected override bool FactsKnown => _facts != null;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGItemFactsEvent>(OnFacts);
    }

    /// <summary>Asks the server for its facts, once for a connection.</summary>
    public void Ask()
    {
        if (_asked)
            return;

        _asked = true;
        RaiseNetworkEvent(new WGItemFactsRequestEvent());
    }

    private void OnFacts(WGItemFactsEvent msg)
    {
        _facts = msg.Facts;
        ForgetKinds();
    }

    protected override WGItemFacts FactsOf(EntityPrototype prototype)
    {
        return _facts?.GetValueOrDefault(prototype.ID) ?? WGItemFacts.None;
    }
}
