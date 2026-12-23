using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceFelinid.Mousehole;

/// <summary>A vent, bin or crack that small animals live in, for a Felinid to wait by.</summary>
[RegisterComponent, Access(typeof(WGMouseholeSystem))]
public sealed partial class WGMouseholeComponent : Component
{
    /// <summary>Until when nothing stirs in it, after a catch.</summary>
    [ViewVariables]
    public TimeSpan EmptyUntil;
}

/// <summary>Catches small animals by waiting beside a hole.</summary>
[RegisterComponent]
public sealed partial class WGMouserComponent : Component
{
    /// <summary>What can come out, each as likely as the next.</summary>
    [DataField]
    public List<EntProtoId> Prey = new();

    /// <summary>The shortest wait before something stirs.</summary>
    [DataField]
    public TimeSpan MinWait = TimeSpan.FromSeconds(20);

    /// <summary>The longest wait before something stirs.</summary>
    [DataField]
    public TimeSpan MaxWait = TimeSpan.FromSeconds(60);

    /// <summary>How long there is to grab it.</summary>
    [DataField]
    public TimeSpan Window = TimeSpan.FromSeconds(2);

    /// <summary>How long a hole is empty after a catch.</summary>
    [DataField]
    public TimeSpan Refill = TimeSpan.FromMinutes(15);

    /// <summary>How close the hole has to be, in tiles.</summary>
    [DataField]
    public float Reach = 1.2f;

    /// <summary>The last catch. There is no other while it lives.</summary>
    [ViewVariables]
    public EntityUid? Catch;
}

/// <summary>Waiting by a hole right now.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGMouseholeSystem))]
public sealed partial class WGMousingComponent : Component
{
    [ViewVariables]
    public EntityUid Hole;

    /// <summary>Where it sits. A step away ends the wait.</summary>
    [ViewVariables]
    public EntityCoordinates At;

    /// <summary>When something stirs.</summary>
    [ViewVariables]
    public TimeSpan StirsAt;

    /// <summary>When it is gone again; null until it stirs.</summary>
    [ViewVariables]
    public TimeSpan? GoneAt;
}

/// <summary>An animal a Felinid caught. It sells for nothing and no player can become it.</summary>
[RegisterComponent, Access(typeof(WGMouseholeSystem))]
public sealed partial class WGFelinidCatchComponent : Component
{
    [ViewVariables]
    public EntityUid Catcher;

    /// <summary>Left at someone's feet already.</summary>
    [ViewVariables]
    public bool Given;
}
