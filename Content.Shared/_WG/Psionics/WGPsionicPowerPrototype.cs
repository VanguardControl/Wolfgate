using Content.Shared._Common.Consent;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Psionics;

/// <summary>One of the seven disciplines.</summary>
[Prototype("wgPsionicDiscipline")]
public sealed partial class WGPsionicDisciplinePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>Where it sits in lists.</summary>
    [DataField]
    public int Order;

    [DataField]
    public SpriteSpecifier? Icon;
}

/// <summary>Which part of the wheel a power belongs to.</summary>
public enum WGPsionicPage : byte
{
    /// <summary>What every psion has, latents included: Be Still, Look, Sink, Overdraw.</summary>
    Core,
    /// <summary>A discipline's power, earned by depth.</summary>
    Power,
    /// <summary>Earned only through events and story.</summary>
    Keystone,
    /// <summary>The Undercurrent: roleplay between those who consent to it. Every psion has it, latents included.</summary>
    Undercurrent,
}

/// <summary>The silence a power makes as it is spent.</summary>
public enum WGPsionicTell : byte
{
    None,
    /// <summary>A short hole in the sound for everyone nearby.</summary>
    Spend,
    /// <summary>A full second of silence, further out.</summary>
    Capstone,
}

/// <summary>
/// One power: what it costs, who can have it, what refuses it and what it does. Each is also an ordinary action, so
/// it can sit on the hotbar as well as the wheel.
/// </summary>
[Prototype("wgPsionicPower")]
public sealed partial class WGPsionicPowerPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    [DataField]
    public WGPsionicPage Page = WGPsionicPage.Power;

    /// <summary>The discipline it belongs to; none for core powers and Keystones.</summary>
    [DataField]
    public ProtoId<WGPsionicDisciplinePrototype>? Discipline;

    /// <summary>
    /// The power this one is a mode of, such as Return for Stop. A mode is granted with its power, whatever its own
    /// page and depth say, and sits beside it on the wheel's outer ring.
    /// </summary>
    [DataField]
    public ProtoId<WGPsionicPowerPrototype>? Parent;

    /// <summary>The depth in its discipline that grants it.</summary>
    [DataField]
    public int Depth = 1;

    /// <summary>Client-only hint. Missing metadata keeps a new power visible.</summary>
    [DataField]
    public Perception.WGPowerContext Context;

    /// <summary>Optional public fixture hint for a specialised instrument. Never used as authorisation.</summary>
    [DataField]
    public EntProtoId? ContextPrototype;

    /// <summary>From this power level on, neither hint counts any more: the power works on anything. 0 for never.</summary>
    [DataField]
    public int ContextFreeRank;

    /// <summary>Allow a deliberate shortcut over a loose item to submit a target.</summary>
    [DataField]
    public bool QuickItem;

    /// <summary>Holds it costs.</summary>
    [DataField]
    public int Cost;

    /// <summary>Spends every Hold the psion carries, and needs at least <see cref="Cost"/>.</summary>
    [DataField]
    public bool SpendsAll;

    /// <summary>As <see cref="SpendsAll"/>, but only when it is aimed at a spot rather than at someone.</summary>
    [DataField]
    public bool SpendsAllOnSpot;

    /// <summary>The action entity that performs it.</summary>
    [DataField(required: true)]
    public EntProtoId Action;

    [DataField]
    public SpriteSpecifier? Icon;

    /// <summary>Where it sits among the powers of its page.</summary>
    [DataField]
    public int Order;

    [DataField]
    public WGPsionicTell Tell = WGPsionicTell.Spend;

    /// <summary>Whether hexes open on what it touched. Off for a power with pictures of its own.</summary>
    [DataField]
    public bool Shimmer = true;

    /// <summary>Whether the target has to be in sight.</summary>
    [DataField]
    public bool NeedsSight = true;

    /// <summary>Done to someone who may not want it: logged, increases exposure, and it ends the Undercurrent.</summary>
    [DataField]
    public bool Hostile;

    /// <summary>It is a kindness to somebody dying, whatever it is to anyone else.</summary>
    [DataField]
    public bool HelpsDying;

    /// <summary>Lasts only <c>wg.psionics.chrome_factor</c> as long on someone whose augments work.</summary>
    [DataField]
    public bool ChromeResists;

    /// <summary>Fails outright on synthetics, who are too loud to grip.</summary>
    [DataField]
    public bool SyntheticImmune;

    /// <summary>Only works on living minds: it finds nothing to hold in objects and the dead.</summary>
    [DataField]
    public bool NeedsMind;

    /// <summary>A consent toggle the target must have on, or the power finds nothing to hold.</summary>
    [DataField]
    public ProtoId<ConsentTogglePrototype>? Consent;

    /// <summary>A ship-scale power. While the ship-scale switch is off the psion gets <see cref="SafeVariant"/> instead.</summary>
    [DataField]
    public bool ShipScale;

    [DataField]
    public ProtoId<WGPsionicPowerPrototype>? SafeVariant;

    /// <summary>Only this species can be granted it.</summary>
    [DataField]
    public ProtoId<SpeciesPrototype>? Species;

    /// <summary>Extra exposure each time it is used, on top of what its Holds cost.</summary>
    [DataField]
    public float Attention;

    /// <summary>Usable while sunk in the Undertow. Most powers need the psion to surface first.</summary>
    [DataField]
    public bool WhileSunk;

    /// <summary>What it does, in order. The power is refunded if the first effect finds nothing to do.</summary>
    [DataField(serverOnly: true)]
    public List<WGPsionicEffect> Effects = new();
}

/// <summary>One thing a power does. Effects live on the server; the client only knows a power's face.</summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class WGPsionicEffect
{
    /// <summary>Does it. False if there was nothing to do, which refunds the power when it is the first effect.</summary>
    public abstract bool Cast(WGPsionicCastArgs args);
}

/// <summary>One use of a power, as its effects see it.</summary>
public sealed class WGPsionicCastArgs
{
    public readonly IEntityManager EntMan;
    public readonly EntityUid User;
    public readonly WGPsionComponent Psion;
    public readonly WGPsionicPowerPrototype Power;

    /// <summary>Who or what it was aimed at, if anything.</summary>
    public EntityUid? Target;

    /// <summary>Where it was aimed: the target's place, the chosen spot, or the psion's own.</summary>
    public EntityCoordinates Coords;

    /// <summary>Holds this use cost, borrowed ones included.</summary>
    public int Spent;

    /// <summary>What durations are multiplied by: below 1 on a target whose augments work.</summary>
    public float Scale = 1f;

    /// <summary>
    /// Set by the first effect before it returns false, to tell the psion why in its own words (already localized).
    /// Left alone, they are told their reach found nothing to hold.
    /// </summary>
    public string? Refusal;

    public WGPsionicCastArgs(IEntityManager entMan, EntityUid user, WGPsionComponent psion, WGPsionicPowerPrototype power)
    {
        EntMan = entMan;
        User = user;
        Psion = psion;
        Power = power;
    }

    public Color Colour => Psion.Colour;

    /// <summary>A duration in seconds, shortened by whatever resists this use.</summary>
    public TimeSpan Seconds(float seconds)
    {
        return TimeSpan.FromSeconds(seconds * Scale);
    }
}
