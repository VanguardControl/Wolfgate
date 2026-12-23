using Content.Shared.Alert;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PlayerAsk;

/// <summary>What this player is being asked, one question per alert.</summary>
[RegisterComponent, Access(typeof(WGPlayerAskSystem))]
public sealed partial class WGAskedComponent : Component
{
    [ViewVariables]
    public Dictionary<ProtoId<AlertPrototype>, WGPlayerAsk> Asks = new();
}

/// <summary>One question: who asks, and until when it can be answered.</summary>
public readonly record struct WGPlayerAsk(EntityUid Asker, TimeSpan Until);

/// <summary>Raised on the one who asked when the other player said yes in time.</summary>
[ByRefEvent]
public readonly record struct WGAskAcceptedEvent(EntityUid Asked, ProtoId<AlertPrototype> Alert);
