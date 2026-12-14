using Content.Shared._WG.Modsuits;
using Content.Shared.Chat.Prototypes;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// On a bonded Protean: a stapled, unplayed Protean body that lives in its <see cref="WGProteanBondedHarnessComponent"/>
/// harness and powers it. It has no actions, no mind and no player layer; the server's <c>WGProteanBondedSystem</c> runs
/// its needs and its reactions.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGProteanBondedComponent : Component
{
    /// <summary>The harness it is stapled into.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Harness;

    /// <summary>Name given on spawn; <c>$serial</c> is a four-digit number.</summary>
    [DataField]
    public LocId SerialName = "wg-protean-bonded-serial";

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
    public Dictionary<WGProteanBondedReaction, List<ProtoId<EmotePrototype>>> Emotes = new();

    /// <summary>Short fixed lines it may say for a reaction, rarely.</summary>
    [DataField]
    public Dictionary<WGProteanBondedReaction, List<LocId>> Barks = new();

    /// <summary>Chance a reaction with barks also says one, when the bark cooldown allows.</summary>
    [DataField]
    public float BarkChance = 0.3f;

    /// <summary>Chance it answers being reached for once it has starved.</summary>
    [DataField]
    public float ShyReachChance = 0.5f;

    /// <summary>Emotes its idle sounds come down to once it has starved twice.</summary>
    [DataField]
    public List<ProtoId<EmotePrototype>> WithdrawnIdle = new();

    /// <summary><see cref="BarkChance"/> once it has starved twice.</summary>
    [DataField]
    public float WithdrawnBarkChance = 0.05f;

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
    public Dictionary<WGProteanBondedReaction, TimeSpan> NextOfKind = new();

    /// <summary>The last reactions, newest last, for admins and tests.</summary>
    [ViewVariables]
    public List<WGProteanBondedReaction> Recent = new();

    /// <summary>Below <see cref="HungryMass"/>; networked, as its harness's seams flicker while it is.</summary>
    [DataField, AutoNetworkedField]
    public bool Hungry;

    [ViewVariables]
    public bool Thin;

    /// <summary>When it last ran thin, while it still is; a starvation soon after isn't neglect.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan? ThinSince;

    /// <summary>Its wearer quieted it: no idle, vacuum, hurt or reach sounds. Not saved, so it ends with the round.</summary>
    [ViewVariables]
    public bool Hushed;

    /// <summary>The emote and the line of its last reaction, null for none, for admins and tests.</summary>
    [ViewVariables]
    public ProtoId<EmotePrototype>? LastEmote;

    [ViewVariables]
    public LocId? LastBark;

    [ViewVariables]
    public bool InVacuum;

    /// <summary>It was collapsed at the last update, so the next one that finds it whole reacts to reforming.</summary>
    [ViewVariables]
    public bool Collapsed;
}

/// <summary>
/// On a bonded harness (<c>WGBondedHarness</c>): it spawns its bonded Protean at map init and works as a plain modsuit for
/// whoever wears it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGProteanBondedHarnessComponent : Component
{
    /// <summary>The bonded Protean spawned into the harness.</summary>
    [DataField]
    public EntProtoId Bonded = "MobWGProteanBonded";

    /// <summary>
    /// Times its Protean has collapsed from neglect. Kept on the harness for whoever owns it to persist; repeated
    /// neglect lapses the purchase.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int NeglectCollapses;

    /// <summary>How long its Protean must have been thin before starving for it to count as neglect.</summary>
    [DataField]
    public TimeSpan NeglectTime = TimeSpan.FromSeconds(60);

    /// <summary>How long a player Protean takes to loosen the staple, which collapses the Protean inside.</summary>
    [DataField]
    public TimeSpan LoosenTime = TimeSpan.FromSeconds(60);

    /// <summary>Someone loosening the staple right now; the harness shakes meanwhile.</summary>
    [ViewVariables]
    public DoAfterId? Loosening;

    /// <summary>How long a player Protean takes to pull the staple.</summary>
    [DataField]
    public TimeSpan FreeTime = TimeSpan.FromSeconds(6);

    /// <summary>How long reaching for the bonded Protean takes.</summary>
    [DataField]
    public TimeSpan ReachTime = TimeSpan.FromSeconds(2);

    /// <summary>How long the wearer takes to change its plates for others they own.</summary>
    [DataField]
    public TimeSpan SwapTime = TimeSpan.FromSeconds(5);

    /// <summary>Components a freed Protean is given, taken from this prototype where it lacks them.</summary>
    [DataField]
    public EntProtoId FreedLayer = "MobWGProtean";

    [DataField]
    public LocId GhostRoleName = "wg-protean-bonded-role-name";

    [DataField]
    public LocId GhostRoleDescription = "wg-protean-bonded-role-desc";

    [DataField]
    public LocId GhostRoleRules = "wg-protean-bonded-role-rules";
}

/// <summary>What a bonded Protean is reacting to.</summary>
[Serializable, NetSerializable]
public enum WGProteanBondedReaction : byte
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
    Reached,
}

/// <summary>A player Protean finished pulling the staple out of a bonded Protean.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanBondedFreeDoAfterEvent : SimpleDoAfterEvent;

/// <summary>A player Protean finished loosening the staple of a bonded Protean.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanBondedLoosenDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Someone finished reaching for a bonded Protean.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanBondedReachDoAfterEvent : SimpleDoAfterEvent;

/// <summary>A bonded harness's buyer finished changing its plates.</summary>
[Serializable, NetSerializable]
public sealed partial class WGBondedSuitSwapDoAfterEvent : DoAfterEvent
{
    [DataField(required: true)]
    public ProtoId<ModPatternPrototype> Pattern;

    private WGBondedSuitSwapDoAfterEvent()
    {
    }

    public WGBondedSuitSwapDoAfterEvent(ProtoId<ModPatternPrototype> pattern)
    {
        Pattern = pattern;
    }

    public override DoAfterEvent Clone() => new WGBondedSuitSwapDoAfterEvent(Pattern);
}

/// <summary>
/// Sent to a player with the character slots of theirs that are in the round, whose bonded suit can't be sold.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGBondedSuitInRoundEvent(List<int> slots) : EntityEventArgs
{
    public readonly List<int> Slots = slots;
}

/// <summary>
/// Raised on the harness, and broadcast, once a bonded Protean is freed: the staple is out, the Protean is a ghost role
/// and the harness is its own. The purchase behind the harness is gone.
/// </summary>
[ByRefEvent]
public readonly record struct WGProteanBondedFreedEvent(EntityUid Harness, EntityUid Protean, EntityUid Freer);

/// <summary>
/// Raised on the harness when its bonded Protean starves, before it counts as neglect. Cancelled when it wasn't thin for
/// long, or when someone other than its owner wears it, wore it last, or wore it until a moment ago.
/// </summary>
[ByRefEvent]
public record struct WGProteanBondedNeglectAttemptEvent(EntityUid? Wearer, bool Cancelled);

/// <summary>Raised on the harness each time its bonded Protean starves from neglect.</summary>
[ByRefEvent]
public readonly record struct WGProteanBondedNeglectedEvent(EntityUid Protean, int Collapses);

/// <summary>Raised on a bonded Protean after it reacts, with what it reacted to.</summary>
[ByRefEvent]
public readonly record struct WGProteanBondedReactedEvent(WGProteanBondedReaction Reaction);
