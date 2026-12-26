using Content.Shared.Actions;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Asf;

/// <summary>Send a perched survey moth to a tile or call a flying one home.</summary>
public sealed partial class WGPipSurveyEvent : WorldTargetActionEvent;

/// <summary>Animation state of a survey moth away from its perch.</summary>
[Serializable, NetSerializable]
public enum WGPipVisuals : byte
{
    Phase,
}

/// <summary>States used by the in-flight sprite.</summary>
[Serializable, NetSerializable]
public enum WGPipPhase : byte
{
    Lift,
    Fly,
    Survey,
    Greet,
    Return,
    Land,
}
