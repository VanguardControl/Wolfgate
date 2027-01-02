using System.Numerics;
using Content.Shared._WG.Psionics.Lab;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Psionics;

/// <summary>
/// A psion: the Holds they carry, how deep they are and what they can do. Sent to its owner only, so nobody else
/// learns how loaded a psion is.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class WGPsionComponent : Component
{
    public override bool SendOnlyToOwner => true;

    /// <summary>The worst grade of resonance burn.</summary>
    public const int MaxStrain = 3;

    /// <summary>Lit edges of the hex: states drawn from the field and kept coherent.</summary>
    [DataField, AutoNetworkedField]
    public int Holds;

    /// <summary>Edges borrowed by overdraw. They are paid back before any new edge lights.</summary>
    [DataField, AutoNetworkedField]
    public int Debt;

    /// <summary>Three grades of resonance burn, independent of the Focus still owed.</summary>
    [DataField, AutoNetworkedField]
    public int Strain;

    /// <summary>Seconds of ordinary recovery left. Separate from a storyteller's Stilling.</summary>
    [DataField, AutoNetworkedField]
    public float BurnoutRemaining;

    [DataField]
    public float RestSeconds;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan BlackoutWindow;

    [DataField]
    public bool SawBreach;

    public int UsableCapacity => BurnoutRemaining > 0f
        ? 0
        : Math.Max(1, WGPsionicHolds.Capacity(PrimaryDepth) - Math.Max(0, Strain - 1));

    [DataField, AutoNetworkedField]
    public ProtoId<WGPsionicDisciplinePrototype>? Primary;

    [DataField, AutoNetworkedField]
    public ProtoId<WGPsionicDisciplinePrototype>? Secondary;

    /// <summary>0 for a latent, up to 4.</summary>
    [DataField, AutoNetworkedField]
    public int PrimaryDepth;

    /// <summary>0 to 2.</summary>
    [DataField, AutoNetworkedField]
    public int SecondaryDepth;

    /// <summary>Power level, which the depths follow. See <see cref="WGPsionicRanks"/>. The ASF's own ranks are a separate thing.</summary>
    [DataField, AutoNetworkedField]
    public int Rank;

    /// <summary>Experience earned towards the next power level.</summary>
    [DataField, AutoNetworkedField]
    public float Experience;

    /// <summary>Enough experience is banked: a shrine's trial will raise the power level.</summary>
    [DataField, AutoNetworkedField]
    public bool TrialReady;

    /// <summary>Where the nearest shrine on their map floats, in the world. Null if there is none.</summary>
    [DataField, AutoNetworkedField]
    public Vector2? ShrineAt;

    /// <summary>Something waits for them at <see cref="ShrineAt"/>: a trial, or a discipline still to choose.</summary>
    [DataField, AutoNetworkedField]
    public bool Pulled;

    /// <summary>The psion's own colour, on everything their powers touch.</summary>
    [DataField, AutoNetworkedField]
    public Color Colour = WGPsionics.FieldBlue;

    /// <summary>Being Still: standing quiet and drawing.</summary>
    [DataField, AutoNetworkedField]
    public bool Still;

    /// <summary>The next power may borrow Holds the psion doesn't have.</summary>
    [DataField, AutoNetworkedField]
    public bool OverdrawArmed;

    /// <summary>How far the next edge has lit, 0 to 1.</summary>
    [DataField, AutoNetworkedField]
    public float Progress;

    /// <summary>Edges per second being drawn right now; 0 when nothing is.</summary>
    [DataField, AutoNetworkedField]
    public float DrawRate;

    /// <summary>How quiet it is here, as the psion feels it.</summary>
    [DataField, AutoNetworkedField]
    public WGPsionicQuiet Quiet;

    /// <summary>The field's strength where the psion stands; 1 is Central with every anchor standing.</summary>
    [DataField, AutoNetworkedField]
    public float Field = 1f;

    /// <summary>The suppression field they stand in, from a lab's interference generator. Ordinary people never learn of it.</summary>
    [DataField, AutoNetworkedField]
    public WGEsperInterferenceLevel Interference;

    /// <summary>The psion is stilled until this time: nothing can be drawn.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan StilledUntil;

    /// <summary>Every power the psion can use now, in wheel order.</summary>
    [DataField, AutoNetworkedField]
    public List<ProtoId<WGPsionicPowerPrototype>> Powers = new();

    /// <summary>Keystones this character has been granted, whether or not the current settings allow them.</summary>
    [DataField, AutoNetworkedField]
    public List<ProtoId<WGPsionicPowerPrototype>> Keystones = new();

    /// <summary>Whether the body carries augments. They are all dormant for as long as it is a psion's.</summary>
    [DataField, AutoNetworkedField]
    public bool Chrome;

    /// <summary>Whether they have been told so this round.</summary>
    [ViewVariables]
    public bool ToldOfChrome;

    /// <summary>An admin has taken the Undercurrent page away from this psion.</summary>
    [DataField, AutoNetworkedField]
    public bool UndercurrentBarred;

    /// <summary>Powers still new to them, and how many more uses each needs before it stops burning.</summary>
    [DataField, AutoNetworkedField]
    public Dictionary<ProtoId<WGPsionicPowerPrototype>, int> Practice = new();

    /// <summary>The ASF has appointed them Astral. An admin gives it and takes it back, and it changes nothing they can do.</summary>
    [DataField, AutoNetworkedField]
    public bool Astral;

    // Server only from here.

    /// <summary>The button for the Esper window.</summary>
    [DataField]
    public EntityUid? EsperAction;

    /// <summary>The button that shuts their eyes.</summary>
    [DataField]
    public EntityUid? EyesAction;

    /// <summary>How far the next edge has slipped, 0 to 1.</summary>
    [DataField]
    public float Slip;

    /// <summary>Accumulated field exposure.</summary>
    [DataField]
    public float Attention;

    /// <summary>Highest response stage already reached at this exposure.</summary>
    [DataField]
    public int Rung;

    /// <summary>Holds borrowed lately, which is what earns the order to be silent.</summary>
    [DataField]
    public int BloodPaid;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan BloodPaidReset;

    /// <summary>Where Be Still began. Moving off it ends the draw.</summary>
    [DataField]
    public Vector2 StillAt;

    [DataField]
    public EntityUid? StillParent;

    /// <summary>The action entity behind each power.</summary>
    [DataField]
    public Dictionary<string, EntityUid> Actions = new();

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextChromeCheck;

    /// <summary>Experience earned this round from each capped source.</summary>
    [DataField]
    public float EarnedStillness;

    [DataField]
    public float EarnedUse;

    [DataField]
    public float EarnedCompany;

    /// <summary>The round those three were earned in.</summary>
    [DataField]
    public int EarnedRound;

    /// <summary>When talking in company next earns anything.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextCompany;

    /// <summary>
    /// The discipline the character's awakening leaned towards, once they have been asked. The server's alone: growth is a
    /// little quicker along it, which players aren't told.
    /// </summary>
    [DataField]
    public ProtoId<WGPsionicDisciplinePrototype>? Affinity;

    /// <summary>When using each new power next teaches anything.</summary>
    public readonly Dictionary<string, TimeSpan> PracticeNext = new();

    /// <summary>Something that is kept between rounds has changed since it was last saved.</summary>
    [DataField]
    public bool Unsaved;
}

/// <summary>How quiet a place is to a psion, coarsely.</summary>
public enum WGPsionicQuiet : byte
{
    /// <summary>Nothing reaches them: the fastest draw.</summary>
    Silent,
    /// <summary>Quiet enough to draw.</summary>
    Quiet,
    /// <summary>Too loud to draw, quiet enough to keep what they hold.</summary>
    Murmur,
    /// <summary>Holds are slipping.</summary>
    Loud,
    /// <summary>A dampener is running: nothing can be drawn and Holds go fast.</summary>
    Dampened,
}
