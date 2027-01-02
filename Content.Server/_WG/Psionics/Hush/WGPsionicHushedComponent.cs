using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Hush;

/// <summary>
/// Someone whose voice the field has taken for a while. Nothing they say reaches anyone: speech, whisper or headset.
/// Emotes and writing still work.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicHushedComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    /// <summary>The psion whose colour the hush is drawn in, if any.</summary>
    [DataField]
    public EntityUid? Source;

    /// <summary>When the bystanders were last told that no sound comes out.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextShown;
}
