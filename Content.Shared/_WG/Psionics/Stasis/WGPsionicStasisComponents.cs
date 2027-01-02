using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Psionics.Stasis;

/// <summary>Catch: the next shot or beam at this psion stops a hand's breadth away.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGPsionicCatchComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    /// <summary>How far from the psion's centre a shot stops.</summary>
    [DataField, AutoNetworkedField]
    public float Radius = 0.6f;

    [DataField, AutoNetworkedField]
    public Color Colour = Color.White;

    /// <summary>How long a caught round hangs before it drops.</summary>
    [DataField]
    public TimeSpan Hang = TimeSpan.FromSeconds(2);
}

/// <summary>Barrier: a shell of hexes round the psion that soaks shots and thrown things until it breaks.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGPsionicBarrierComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    /// <summary>Damage it can still soak.</summary>
    [DataField, AutoNetworkedField]
    public float Amount;

    [DataField, AutoNetworkedField]
    public float Max = 1f;

    [DataField, AutoNetworkedField]
    public float Radius = 0.8f;

    [DataField, AutoNetworkedField]
    public Color Colour = Color.White;

    /// <summary>What a blast's damage is multiplied by against the shell.</summary>
    [DataField]
    public float ExplosionFactor = 4f;

    /// <summary>What a thrown thing with no damage of its own costs the shell.</summary>
    [DataField]
    public float ThrownCost = 5f;

    /// <summary>Not Yet: the psion means to hold it for one more hit when it should break.</summary>
    [DataField]
    public bool Braced;

    /// <summary>It should have broken, and is being held for one more hit.</summary>
    [DataField, AutoNetworkedField]
    public bool PastLimit;
}

/// <summary>Hold: frozen in place. Cannot move, act or fall, and nothing hurts them; rounds stop at their skin.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGPsionicHeldComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    [DataField, AutoNetworkedField]
    public float Radius = 0.5f;

    [DataField, AutoNetworkedField]
    public Color Colour = Color.White;

    /// <summary>Held while dying: their blood and their decline are slowed, and a medic may still treat them.</summary>
    [DataField, AutoNetworkedField]
    public bool Dying;

    /// <summary>The metabolic multiplier applied while dying, to take back exactly on release.</summary>
    [DataField]
    public float Metabolism;

    [DataField]
    public EntityUid? Psion;
}

/// <summary>Stop: a dome where every round that enters hangs in the air and thrown things freeze.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGPsionicStopFieldComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    [DataField, AutoNetworkedField]
    public TimeSpan Start;

    [DataField, AutoNetworkedField]
    public float Radius = 2f;

    [DataField, AutoNetworkedField]
    public Color Colour = Color.White;

    [DataField, AutoNetworkedField]
    public EntityUid? Psion;
}

/// <summary>Ward: one tile of a still pane across an opening. Air stops at it; people, shots and light go through.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGPsionicWardComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    /// <summary>The pane runs east to west across its tile, and not north to south.</summary>
    [DataField, AutoNetworkedField]
    public bool Across;

    [DataField, AutoNetworkedField]
    public Color Colour = Color.White;

    [DataField]
    public EntityUid? Psion;
}

/// <summary>A round or a thrown thing stopped in the air by Stasis, rimmed in the psion's colour until it drops.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGPsionicCaughtComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Release;

    [DataField, AutoNetworkedField]
    public Color Colour = Color.White;

    /// <summary>The map velocity it was stopped with, for Return.</summary>
    [DataField]
    public Vector2 Velocity;

    /// <summary>The dome holding it, if a dome caught it.</summary>
    [DataField]
    public EntityUid? Field;

    /// <summary>What the round's own <see cref="Content.Shared.Projectiles.ProjectileComponent.NoDamageDelete"/> was, for when it is let go.</summary>
    [DataField]
    public bool NoDamageDelete = true;
}
