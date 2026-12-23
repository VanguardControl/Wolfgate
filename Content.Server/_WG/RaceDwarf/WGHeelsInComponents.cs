using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceDwarf;

/// <summary>A body that can see one building, mining or repair job through whatever hits it.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGHeelsInComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionHeelsIn";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>The wait between uses, from when a job starts.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(2);

    /// <summary>How long it waits for a job before it lets go again, at no cost.</summary>
    [DataField]
    public TimeSpan WaitForJob = TimeSpan.FromSeconds(30);

    /// <summary>How long after giving up no other job can be started.</summary>
    [DataField]
    public TimeSpan GiveUpWait = TimeSpan.FromSeconds(20);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUse;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NoJobsUntil;
}

/// <summary>On a <see cref="WGHeelsInComponent"/> body while it waits for a job, does one or has just given one up.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGHeelsInActiveComponent : Component
{
    /// <summary>When it began to wait for a job, or null once it has one or has given up.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan? WaitingSince;

    /// <summary>The do-after it is seeing through.</summary>
    [ViewVariables]
    public ushort? Job;
}
