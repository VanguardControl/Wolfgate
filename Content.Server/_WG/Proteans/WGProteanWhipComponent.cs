namespace Content.Server._WG.Proteans;

/// <summary>On an alloy whip: how it drags people in and takes what they hold.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGProteanWhipComponent : Component
{
    /// <summary>How often a hit can pull or disarm.</summary>
    [DataField]
    public TimeSpan CatchCooldown = TimeSpan.FromSeconds(5);

    /// <summary>When the next hit can.</summary>
    [DataField, AutoPausedField]
    public TimeSpan NextCatch;

    /// <summary>A target this close loses what they hold; one farther off is pulled.</summary>
    [DataField]
    public float CloseRange = 1.5f;

    /// <summary>How far a pull drags someone, at most.</summary>
    [DataField]
    public float PullDistance = 2f;

    /// <summary>How far from whoever holds the whip a pull stops.</summary>
    [DataField]
    public float StopShort = 0.8f;

    [DataField]
    public float PullSpeed = 8f;
}
