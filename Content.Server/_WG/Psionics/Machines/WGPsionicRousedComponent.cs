using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Machines;

/// <summary>A dead machine running on a psion. Everything goes back to how it was when this is removed.</summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(WGPsionicRouseSystem))]
public sealed partial class WGPsionicRousedComponent : Component
{
    [DataField]
    public EntityUid Psion;

    [DataField]
    public Color Colour = Color.White;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    /// <summary>When it next shimmers, to say it is still being carried.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPulse;

    /// <summary>It is a machine that runs on power, not a cell.</summary>
    [DataField]
    public bool Receiver;

    /// <summary>It drew that power from the walls, and needs it again afterwards.</summary>
    [DataField]
    public bool WasFed;

    /// <summary>Somebody had switched it off, so it goes off again.</summary>
    [DataField]
    public bool WasOff;

    /// <summary>The flat cell that was lent a charge, wherever it is by now.</summary>
    [DataField]
    public EntityUid? Cell;

    [DataField]
    public float Lent;
}
