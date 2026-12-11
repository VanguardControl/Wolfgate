using Content.Shared.Chat.Prototypes;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// On a kept Protean: a stapled, unplayed Protean body that lives in its <see cref="WGProteanKeptHarnessComponent"/>
/// harness and powers it. It has no actions, no mind and no player layer; the server's <c>WGProteanKeptSystem</c> runs
/// its needs and its reactions.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGProteanKeptComponent : Component
{
    /// <summary>The harness it is stapled into.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Harness;

    /// <summary>Name given on spawn; <c>$serial</c> is a four-digit number.</summary>
    [DataField]
    public LocId SerialName = "wg-protean-kept-serial";

    /// <summary>Below this much mass it counts as hungry and says so once.</summary>
    [DataField]
    public float HungryMass = 25f;

    /// <summary>Damage to the wearer, before armour, that it reacts to.</summary>
    [DataField]
    public float HurtThreshold = 5f;

    /// <summary>Pressure around the wearer, in kPa, below which it reacts to vacuum.</summary>
    [DataField]
    public float VacuumPressure = 20f;

    /// <summary>Emotes it picks from for each reaction, all with sounds.</summary>
    [DataField]
    public Dictionary<WGProteanKeptReaction, List<ProtoId<EmotePrototype>>> Emotes = new();

    /// <summary>Short fixed lines it may say for a reaction, rarely.</summary>
    [DataField]
    public Dictionary<WGProteanKeptReaction, List<LocId>> Barks = new();

    /// <summary>Chance a reaction with barks also says one, when the bark cooldown allows.</summary>
    [DataField]
    public float BarkChance = 0.3f;

    /// <summary>Least time between two barks.</summary>
    [DataField]
    public TimeSpan BarkCooldown = TimeSpan.FromMinutes(4);

    /// <summary>Least time between two reactions of the same kind.</summary>
    [DataField]
    public TimeSpan ReactionCooldown = TimeSpan.FromSeconds(20);

    /// <summary>Least time between any two reactions, so they don't stack.</summary>
    [DataField]
    public TimeSpan ReactionGap = TimeSpan.FromSeconds(2);

    /// <summary>Shortest wait for an idle sound while worn.</summary>
    [DataField]
    public TimeSpan IdleMin = TimeSpan.FromMinutes(3);

    /// <summary>Longest wait for an idle sound while worn.</summary>
    [DataField]
    public TimeSpan IdleMax = TimeSpan.FromMinutes(7);

    /// <summary>How often the wearer's surroundings are checked.</summary>
    [DataField]
    public TimeSpan EnvironmentInterval = TimeSpan.FromSeconds(5);

    [DataField, AutoPausedField]
    public TimeSpan NextReaction;

    [DataField, AutoPausedField]
    public TimeSpan NextBark;

    [DataField, AutoPausedField]
    public TimeSpan NextIdle;

    [DataField, AutoPausedField]
    public TimeSpan NextEnvironment;

    /// <summary>When each kind of reaction may next fire.</summary>
    [ViewVariables]
    public Dictionary<WGProteanKeptReaction, TimeSpan> NextOfKind = new();

    /// <summary>The last reactions, newest last, for admins and tests.</summary>
    [ViewVariables]
    public List<WGProteanKeptReaction> Recent = new();

    [ViewVariables]
    public bool Hungry;

    [ViewVariables]
    public bool Thin;

    [ViewVariables]
    public bool InVacuum;

    /// <summary>It was collapsed at the last update, so the next one that finds it whole reacts to reforming.</summary>
    [ViewVariables]
    public bool Collapsed;
}

/// <summary>
/// On a kept harness (<c>WGKeptHarness</c>): it spawns its kept Protean at map init and works as a plain modsuit for
/// whoever wears it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGProteanKeptHarnessComponent : Component
{
    /// <summary>The kept Protean spawned into the harness.</summary>
    [DataField]
    public EntProtoId Kept = "MobWGProteanKept";

    /// <summary>
    /// Times its Protean has collapsed from starvation. Kept on the harness for whoever owns it to persist; repeated
    /// neglect lapses the purchase.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int NeglectCollapses;

    /// <summary>How long a player Protean takes to pull the staple.</summary>
    [DataField]
    public TimeSpan FreeTime = TimeSpan.FromSeconds(6);

    /// <summary>Components a freed Protean is given, taken from this prototype where it lacks them.</summary>
    [DataField]
    public EntProtoId FreedLayer = "MobWGProtean";

    [DataField]
    public LocId GhostRoleName = "wg-protean-kept-role-name";

    [DataField]
    public LocId GhostRoleDescription = "wg-protean-kept-role-desc";

    [DataField]
    public LocId GhostRoleRules = "wg-protean-kept-role-rules";
}

/// <summary>What a kept Protean is reacting to.</summary>
[Serializable, NetSerializable]
public enum WGProteanKeptReaction : byte
{
    Worn,
    TakenOff,
    Fed,
    Hungry,
    Thin,
    Collapse,
    Reform,
    WearerHurt,
    Vacuum,
    Idle,
}

/// <summary>A player Protean finished pulling the staple out of a kept Protean.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanKeptFreeDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Raised on the harness, and broadcast, once a kept Protean is freed: the staple is out, the Protean is a ghost role
/// and the harness is its own. The purchase behind the harness is gone.
/// </summary>
[ByRefEvent]
public readonly record struct WGProteanKeptFreedEvent(EntityUid Harness, EntityUid Protean, EntityUid Freer);

/// <summary>Raised on the harness each time its kept Protean collapses from starvation.</summary>
[ByRefEvent]
public readonly record struct WGProteanKeptNeglectedEvent(EntityUid Protean, int Collapses);

/// <summary>Raised on a kept Protean after it reacts, with what it reacted to.</summary>
[ByRefEvent]
public readonly record struct WGProteanKeptReactedEvent(WGProteanKeptReaction Reaction);
