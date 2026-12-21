using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.PrisonerBags;

/// <summary>Appearance of a prisoner transport bag.</summary>
[Serializable, NetSerializable]
public enum WGPrisonerBagVisuals : byte
{
    State,
}

/// <summary>Displayed state of a prisoner transport bag.</summary>
[Serializable, NetSerializable]
public enum WGPrisonerBagState : byte
{
    Folded,
    Open,
    Closed,
    Cinched,
}

/// <summary>Completes an attempt to escape a cinched bag.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPrisonerBagEscapeEvent : DoAfterEvent
{
    [DataField]
    public int Version;

    public WGPrisonerBagEscapeEvent(int version)
    {
        Version = version;
    }

    public override DoAfterEvent Clone() => this;
}
