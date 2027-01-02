using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Response;

/// <summary>Time spent in company and offer history for the round.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGFieldExposureComponent : Component
{
    /// <summary>Time in company, counted once for every stretch of talk or emoting with someone else close by.</summary>
    [DataField]
    public float Company;

    /// <summary>When talking next counts.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextCredit;

    /// <summary>An offer has been made, regardless of the reply.</summary>
    [DataField]
    public bool Offered;
}

/// <summary>Temporary boost with an eye colour override, followed by Stilling.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGFieldBoostComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    /// <summary>The colour their eyes were, to give back.</summary>
    [DataField]
    public Color? Eyes;
}
