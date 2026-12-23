using Content.Shared.Alert;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceAvali.SharedShell;

/// <summary>Lets an Avali take the person it carries into its nanite shell.</summary>
[RegisterComponent, Access(typeof(WGSharedShellSystem))]
public sealed partial class WGSharedShellComponent : Component
{
    [DataField]
    public ProtoId<AlertPrototype> AskAlert = "WGSharedShellAsk";

    [DataField]
    public ProtoId<AlertPrototype> InsideAlert = "WGSharedShellInside";

    /// <summary>How long someone who is awake has to accept.</summary>
    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(10);

    /// <summary>A hit of more damage than this breaks the shell while someone shares it.</summary>
    [DataField]
    public FixedPoint2 BreakDamage = 20;

    /// <summary>How long it takes to pull an unconscious guest out.</summary>
    [DataField]
    public TimeSpan PullOutTime = TimeSpan.FromSeconds(5);

    /// <summary>Kelvin a second the cold inside takes off a guest that isn't an Avali. A human's body makes up about one.</summary>
    [DataField]
    public float ChillPerSecond = 3f;

    /// <summary>The cold inside brings nobody below this. Most bodies take damage from 260 K.</summary>
    [DataField]
    public float ChillFloor = 265f;

    /// <summary>Who was asked, and until when.</summary>
    [ViewVariables]
    public EntityUid? Asked;

    [ViewVariables]
    public TimeSpan AskedUntil;

    /// <summary>Who goes in when the shell closes.</summary>
    [ViewVariables]
    public EntityUid? Guest;

    /// <summary>The guest said yes, so they are taken in awake.</summary>
    [ViewVariables]
    public bool Agreed;
}

/// <summary>An Avali whose shell has someone else in it now.</summary>
[RegisterComponent, Access(typeof(WGSharedShellSystem))]
public sealed partial class WGShellHostComponent : Component
{
    [ViewVariables]
    public EntityUid Guest;

    /// <summary>The damage of this tick's hit so far: a blast arrives limb by limb.</summary>
    [ViewVariables]
    public FixedPoint2 HitDamage;

    [ViewVariables]
    public GameTick HitTick;
}

/// <summary>Marks the action that closes the shell, which first asks whoever is carried.</summary>
[RegisterComponent]
public sealed partial class WGSharedShellActionComponent : Component;
