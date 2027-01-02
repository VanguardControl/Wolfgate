namespace Content.Server._WG.Numob;

/// <summary>A mob that comes on behind the shield it holds: up while whoever it hunts is out of reach, and down to strike. Without a shield it does nothing.</summary>
[RegisterComponent, Access(typeof(MobShieldSystem))]
public sealed partial class MobShieldComponent : Component
{
    /// <summary>How near whoever it hunts has to be for it to lower the shield, in tiles.</summary>
    [DataField]
    public float LowersAt = 2.6f;

    /// <summary>The stamina damage at which its arm gives out, and that at which it takes the shield up again.</summary>
    [DataField]
    public float Tired = 60f;

    [DataField]
    public float Rested = 30f;

    /// <summary>Seconds between looks.</summary>
    [DataField]
    public float Interval = 0.2f;

    [ViewVariables]
    public TimeSpan NextLook;

    /// <summary>Whether the guard it has up is this one, and no answer to a blow.</summary>
    [ViewVariables]
    public bool Up;

    [ViewVariables]
    public bool Resting;
}
