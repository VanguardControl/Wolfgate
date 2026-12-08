using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.QuickSignals;

/// <summary>One signal a player can send over shortband from the signal wheel.</summary>
[Prototype("wgQuickSignal")]
public sealed partial class WGQuickSignalPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The signal's full name, as the notice and the chat line give it.</summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>A word short enough for the wheel.</summary>
    [DataField(required: true)]
    public LocId Label;

    [DataField]
    public Color Color = Color.White;

    /// <summary>Tells every listener where the sender was, as a bearing, a distance and coordinates.</summary>
    [DataField]
    public bool Locate;

    /// <summary>Seconds the notice stays up.</summary>
    [DataField]
    public float Duration = 6f;

    /// <summary>Where it sits on the wheel, clockwise from the top.</summary>
    [DataField]
    public int Order;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Machines/quickbeep.ogg");
}
