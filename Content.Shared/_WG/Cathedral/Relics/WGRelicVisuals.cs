using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Relics;

/// <summary>What of a relic can be seen from outside.</summary>
[Serializable, NetSerializable]
public enum WGRelicVisuals : byte
{
    /// <summary>The Shipwright's Nail is in a hull.</summary>
    Driven,
}

/// <summary>What a relic is drawn from.</summary>
public enum WGRelicLayer : byte
{
    Base,
}

/// <summary>On the Precentor's Hand, which goes on conducting: it is held out to whoever is nearest while the tune is theirs.</summary>
[RegisterComponent]
public sealed partial class WGConductingComponent : Component
{
    /// <summary>How it looks held out, and how it looks the rest of the time.</summary>
    [DataField(required: true)]
    public string Out = default!, Beat = default!;
}
