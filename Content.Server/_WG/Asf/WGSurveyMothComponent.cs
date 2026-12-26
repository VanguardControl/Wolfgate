using System.Numerics;
using Content.Shared._WG.Asf;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Asf;

/// <summary>The one physical moth stays in the wearer's neck slot throughout a flight.</summary>
[RegisterComponent]
public sealed partial class WGSurveyMothComponent : Component
{
    [DataField] public EntProtoId SurveyAction = "WGActionPipSurvey";
    [DataField] public EntProtoId FlightSprite = "WGAsfPipFlight";

    public EntityUid? Action;
    public EntityUid? Wearer;
    public TimeSpan NextTap;
    public TimeSpan NextGreeting;
    public TimeSpan ReadyAt;
    public WGPipFlight? Flight;
}

/// <summary>A short excursion in the local frame of one ship.</summary>
public sealed class WGPipFlight
{
    public required EntityUid Sprite;
    public required EntityUid Grid;
    public required Vector2 Start;
    public required Vector2 Target;
    public required TimeSpan Since;
    public WGPipPhase Phase;
    public EntityUid? Partner;
    public bool HadPilot;
    public bool Lamp;
    public bool Returning;
    public string? Reading;
}
