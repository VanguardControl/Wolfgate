using Robust.Shared.Configuration;

namespace Content.Shared._WG.Psionics;

/// <summary>Null's variables. All of them can be changed while the round runs, from her panel or the console.</summary>
[CVarDefs]
public sealed class WGPsionicsCVars
{
#if DEBUG
    public static readonly CVarDef<bool> FieldRehearsal =
        CVarDef.Create("wg.psionics.field_rehearsal", false, CVar.SERVERONLY);
    public static readonly CVarDef<bool> LabReview =
        CVarDef.Create("wg.psionics.lab_review", false, CVar.SERVERONLY);
    public static readonly CVarDef<bool> FieldCapture =
        CVarDef.Create("wg.psionics.field_capture", false, CVar.CLIENTONLY);
#endif
    /// <summary>Local power IDs, independent of the character's current action entities.</summary>
    public static readonly CVarDef<string> Shortcuts =
        CVarDef.Create("wg.psionics.shortcuts", "", CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<string> HiddenPowers =
        CVarDef.Create("wg.psionics.hidden_powers", "", CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> ContextWheel =
        CVarDef.Create("wg.psionics.context_wheel", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>An awakening, or a new choice of path, happens behind shut eyes. Off, a plain window asks instead.</summary>
    public static readonly CVarDef<bool> Mind =
        CVarDef.Create("wg.psionics.mind", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> QuickItems =
        CVarDef.Create("wg.psionics.quick_items", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether psionics works at all. Off, nobody draws and every power refuses.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.psionics.enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Seconds to draw one Hold in true quiet where the field is at full strength.</summary>
    public static readonly CVarDef<float> DrawSeconds =
        CVarDef.Create("wg.psionics.draw.seconds", 4f, CVar.SERVERONLY);

    /// <summary>How loud a place has to be before nothing can be drawn there. A third is one gunshot nearby.</summary>
    public static readonly CVarDef<float> DrawCeiling =
        CVarDef.Create("wg.psionics.draw.ceiling", 0.3f, CVar.SERVERONLY);

    /// <summary>How much faster a psion draws while sunk or inside a silence.</summary>
    public static readonly CVarDef<float> DrawSunk =
        CVarDef.Create("wg.psionics.draw.sunk", 2f, CVar.SERVERONLY);

    /// <summary>Seconds for one Hold to slip away in a hard firefight. Quieter places take in proportion longer.</summary>
    public static readonly CVarDef<float> SlipSeconds =
        CVarDef.Create("wg.psionics.slip.seconds", 10f, CVar.SERVERONLY);

    /// <summary>Below this loudness Holds never slip.</summary>
    public static readonly CVarDef<float> SlipFloor =
        CVarDef.Create("wg.psionics.slip.floor", 0.1f, CVar.SERVERONLY);

    /// <summary>Seconds for one Hold to slip away beside a noise grenade or another dampener.</summary>
    public static readonly CVarDef<float> DampenedSlipSeconds =
        CVarDef.Create("wg.psionics.slip.dampened", 2f, CVar.SERVERONLY);

    /// <summary>How many Holds a psion can spend that they don't have.</summary>
    public static readonly CVarDef<int> OverdrawMax =
        CVarDef.Create("wg.psionics.overdraw.max", 2, CVar.SERVERONLY);

    /// <summary>Seconds a psion blacks out for when they borrow the last Hold they can.</summary>
    public static readonly CVarDef<float> OverdrawBlackout =
        CVarDef.Create("wg.psionics.overdraw.blackout", 4f, CVar.SERVERONLY);

    /// <summary>The chance of brain injury at maximum strain. Lower grades scale it down.</summary>
    public static readonly CVarDef<float> OverdrawBrainChance =
        CVarDef.Create("wg.psionics.overdraw.brain_chance", 0.25f, CVar.SERVERONLY);

    /// <summary>Brain damage for each borrowed Hold, when a cast does hurt it. A human brain has 15 health.</summary>
    public static readonly CVarDef<float> OverdrawBrain =
        CVarDef.Create("wg.psionics.overdraw.brain", 2f, CVar.SERVERONLY);

    /// <summary>Stamina damage for each borrowed Hold.</summary>
    public static readonly CVarDef<float> OverdrawStamina =
        CVarDef.Create("wg.psionics.overdraw.stamina", 35f, CVar.SERVERONLY);

    /// <summary>How much of the field is lost for each Lattice band outward from Central.</summary>
    public static readonly CVarDef<float> FieldBandFalloff =
        CVarDef.Create("wg.psionics.field.band_falloff", 0.15f, CVar.SERVERONLY);

    /// <summary>The field's strength with no anchor left standing, as a share of its strength with all of them.</summary>
    public static readonly CVarDef<float> FieldAnchorFloor =
        CVarDef.Create("wg.psionics.field.anchor_floor", 0.25f, CVar.SERVERONLY);

    /// <summary>The weakest the field gets anywhere.</summary>
    public static readonly CVarDef<float> FieldFloor =
        CVarDef.Create("wg.psionics.field.floor", 0.06f, CVar.SERVERONLY);

    /// <summary>How much stronger the field is right beside the fleet's scout.</summary>
    public static readonly CVarDef<float> FieldScoutBonus =
        CVarDef.Create("wg.psionics.field.scout_bonus", 0.5f, CVar.SERVERONLY);

    /// <summary>How far from the scout its pull on the field reaches.</summary>
    public static readonly CVarDef<float> FieldScoutRange =
        CVarDef.Create("wg.psionics.field.scout_range", 1500f, CVar.SERVERONLY);

    /// <summary>Noise added everywhere for each DEFCON step below 5.</summary>
    public static readonly CVarDef<float> DefconNoise =
        CVarDef.Create("wg.psionics.defcon_noise", 0.03f, CVar.SERVERONLY);

    /// <summary>How far the short silence of a spent power reaches.</summary>
    public static readonly CVarDef<float> TellRadius =
        CVarDef.Create("wg.psionics.tell.radius", 7f, CVar.SERVERONLY);

    /// <summary>How far a capstone's full second of silence reaches.</summary>
    public static readonly CVarDef<float> TellCapstoneRadius =
        CVarDef.Create("wg.psionics.tell.capstone_radius", 15f, CVar.SERVERONLY);

    /// <summary>How far the faint quiet round a drawing psion reaches.</summary>
    public static readonly CVarDef<float> TellDrawRadius =
        CVarDef.Create("wg.psionics.tell.draw_radius", 4f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>How long powers last on someone with powered implants, as a share of the usual.</summary>
    public static readonly CVarDef<float> ChromeFactor =
        CVarDef.Create("wg.psionics.chrome_factor", 0.5f, CVar.SERVERONLY);

    /// <summary>Whether ship-scale powers are allowed. Off, each is swapped for its safer variant.</summary>
    public static readonly CVarDef<bool> ShipScale =
        CVarDef.Create("wg.psionics.ship_scale", true, CVar.SERVERONLY);

    /// <summary>Whether Null answers loud psions by herself. Off, only a storyteller sends her responses.</summary>
    public static readonly CVarDef<bool> NullAutonomy =
        CVarDef.Create("wg.psionics.null.autonomy", false, CVar.SERVERONLY);

    /// <summary>Attention a psion loses each minute they stay quiet.</summary>
    public static readonly CVarDef<float> AttentionDecay =
        CVarDef.Create("wg.psionics.null.attention_decay", 6f, CVar.SERVERONLY);

    /// <summary>Attention for each Hold spent. Hostile powers and capstones add their own on top.</summary>
    public static readonly CVarDef<float> AttentionPerHold =
        CVarDef.Create("wg.psionics.null.attention_hold", 2f, CVar.SERVERONLY);

    /// <summary>Attention for each Hold borrowed.</summary>
    public static readonly CVarDef<float> AttentionPerDebt =
        CVarDef.Create("wg.psionics.null.attention_debt", 18f, CVar.SERVERONLY);

    /// <summary>Minutes the Stilling shuts a psion out for.</summary>
    public static readonly CVarDef<float> StillingMinutes =
        CVarDef.Create("wg.psionics.null.stilling_minutes", 4f, CVar.SERVERONLY);

    /// <summary>Seconds of forced stillness when Null tells a psion to be silent.</summary>
    public static readonly CVarDef<float> SilenceSeconds =
        CVarDef.Create("wg.psionics.null.silence_seconds", 6f, CVar.SERVERONLY);

    /// <summary>Whether Null offers latency by herself to people who fit: no powered implants, and a round spent in company.</summary>
    public static readonly CVarDef<bool> NullOffers =
        CVarDef.Create("wg.psionics.null.offers", false, CVar.SERVERONLY);

    /// <summary>Time in company someone needs before Null may make her offer. One is earned about every twenty seconds of talk.</summary>
    public static readonly CVarDef<float> OfferCompany =
        CVarDef.Create("wg.psionics.null.offer_company", 45f, CVar.SERVERONLY);

    /// <summary>The chance each minute that Null makes her offer to someone who fits.</summary>
    public static readonly CVarDef<float> OfferChance =
        CVarDef.Create("wg.psionics.null.offer_chance", 0.02f, CVar.SERVERONLY);

    /// <summary>The most offers Null makes by herself in a round.</summary>
    public static readonly CVarDef<int> OfferLimit =
        CVarDef.Create("wg.psionics.null.offer_limit", 1, CVar.SERVERONLY);

    /// <summary>Seconds the fleet looks through a psion for, before the Stilling that pays for it.</summary>
    public static readonly CVarDef<float> LookThroughSeconds =
        CVarDef.Create("wg.psionics.null.look_through_seconds", 60f, CVar.SERVERONLY);

    /// <summary>Whether the Undercurrent page can be used at all.</summary>
    public static readonly CVarDef<bool> Undercurrent =
        CVarDef.Create("wg.psionics.undercurrent", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Whether psions earn experience towards their next power level by themselves.</summary>
    public static readonly CVarDef<bool> Progression =
        CVarDef.Create("wg.psionics.progression", true, CVar.SERVERONLY);

    /// <summary>Experience needed for the first power level. Each later one needs this much more than the one before.</summary>
    public static readonly CVarDef<float> RankExperience =
        CVarDef.Create("wg.psionics.rank_experience", 100f, CVar.SERVERONLY);

    /// <summary>The most experience a round of drawing gives.</summary>
    public static readonly CVarDef<float> StillnessCap =
        CVarDef.Create("wg.psionics.experience.stillness_cap", 20f, CVar.SERVERONLY);

    /// <summary>The most experience a round of careful use gives.</summary>
    public static readonly CVarDef<float> UseCap =
        CVarDef.Create("wg.psionics.experience.use_cap", 30f, CVar.SERVERONLY);

    /// <summary>The most experience a round of company gives.</summary>
    public static readonly CVarDef<float> CompanyCap =
        CVarDef.Create("wg.psionics.experience.company_cap", 50f, CVar.SERVERONLY);

    /// <summary>How much more experience a psion earns on the path their awakening leaned towards. Players aren't told.</summary>
    public static readonly CVarDef<float> AffinityBonus =
        CVarDef.Create("wg.psionics.experience.affinity_bonus", 0.1f, CVar.SERVERONLY);

    /// <summary>How many uses a newly learned power burns for before it is trained. 0 for none.</summary>
    public static readonly CVarDef<int> PracticeUses =
        CVarDef.Create("wg.psionics.practice.uses", 3, CVar.SERVERONLY);

    /// <summary>Seconds before another use of the same power teaches anything.</summary>
    public static readonly CVarDef<float> PracticeRest =
        CVarDef.Create("wg.psionics.practice.rest_seconds", 120f, CVar.SERVERONLY);

    /// <summary>The grade of strain that using new powers can bring somebody to. Never the third.</summary>
    public static readonly CVarDef<int> PracticeBurn =
        CVarDef.Create("wg.psionics.practice.burn", 2, CVar.SERVERONLY);

    /// <summary>Seconds an Esper by themselves waits between scans.</summary>
    public static readonly CVarDef<float> ScanRest =
        CVarDef.Create("wg.psionics.scan.rest_seconds", 300f, CVar.SERVERONLY);

    /// <summary>Seconds after a scan before a Handler can start another. Until they have rested, each one burns.</summary>
    public static readonly CVarDef<float> ScanAgain =
        CVarDef.Create("wg.psionics.scan.handler_seconds", 30f, CVar.SERVERONLY);

    /// <summary>Seconds of shaking hands from a power used in a murmur. Twice as long where it is loud. 0 turns tremors off.</summary>
    public static readonly CVarDef<float> TremorSeconds =
        CVarDef.Create("wg.psionics.tremor.seconds", 45f, CVar.SERVERONLY);

    /// <summary>The chance that something slips each time a power is used with shaking hands.</summary>
    public static readonly CVarDef<float> TremorSlip =
        CVarDef.Create("wg.psionics.tremor.slip_chance", 0.15f, CVar.SERVERONLY);

    /// <summary>Seconds an Esper's ears ring after a capstone. Null's voice and her eyes last in proportion. 0 turns it off.</summary>
    public static readonly CVarDef<float> RingingSeconds =
        CVarDef.Create("wg.psionics.ringing.seconds", 75f, CVar.SERVERONLY);

    /// <summary>The chance, once in each burnout, that an Esper can still help somebody who goes down near them. 0 turns it off.</summary>
    public static readonly CVarDef<float> LastChance =
        CVarDef.Create("wg.psionics.last_chance", 0.25f, CVar.SERVERONLY);

    /// <summary>The power level from which an Esper can give their life for somebody who has died.</summary>
    public static readonly CVarDef<int> TradeLevel =
        CVarDef.Create("wg.psionics.trade.level", 3, CVar.SERVERONLY);

    /// <summary>Coherency from one piece of care that was seen through, out of 100.</summary>
    public static readonly CVarDef<float> CoherencyCare =
        CVarDef.Create("wg.psionics.coherency.care", 2f, CVar.SERVERONLY);

    /// <summary>Coherency from one piece of shared work.</summary>
    public static readonly CVarDef<float> CoherencyWork =
        CVarDef.Create("wg.psionics.coherency.work", 1f, CVar.SERVERONLY);

    /// <summary>The most Coherency one pair gains in a round.</summary>
    public static readonly CVarDef<float> CoherencyCap =
        CVarDef.Create("wg.psionics.coherency.cap", 12f, CVar.SERVERONLY);

    /// <summary>Seconds before the same pair can gain more.</summary>
    public static readonly CVarDef<float> CoherencyRest =
        CVarDef.Create("wg.psionics.coherency.rest_seconds", 60f, CVar.SERVERONLY);

    /// <summary>How much better a pair with full Coherency does together, as a share.</summary>
    public static readonly CVarDef<float> CoherencyBonus =
        CVarDef.Create("wg.psionics.coherency.bonus", 0.2f, CVar.SERVERONLY);

    /// <summary>How near a partner has to be for somebody to recover sooner.</summary>
    public static readonly CVarDef<float> CoherencyRange =
        CVarDef.Create("wg.psionics.coherency.range", 6f, CVar.SERVERONLY);

    /// <summary>How many shrines drift in each sector that has a Lattice. None are set adrift at 0.</summary>
    public static readonly CVarDef<int> ShrineCount =
        CVarDef.Create("wg.psionics.shrine.count", 3, CVar.SERVERONLY);

    /// <summary>The nearest a shrine drifts to its sector's centre.</summary>
    public static readonly CVarDef<float> ShrineMinDistance =
        CVarDef.Create("wg.psionics.shrine.min_distance", 900f, CVar.SERVERONLY);

    /// <summary>The furthest a shrine drifts from its sector's centre.</summary>
    public static readonly CVarDef<float> ShrineMaxDistance =
        CVarDef.Create("wg.psionics.shrine.max_distance", 2600f, CVar.SERVERONLY);

    /// <summary>Seconds before a phantom speaks again to a psion who answered it wrongly.</summary>
    public static readonly CVarDef<float> ShrineCooldown =
        CVarDef.Create("wg.psionics.shrine.cooldown", 300f, CVar.SERVERONLY);

    /// <summary>How many questions a phantom asks. Every one has to be answered rightly.</summary>
    public static readonly CVarDef<int> ShrineQuestions =
        CVarDef.Create("wg.psionics.shrine.questions", 3, CVar.SERVERONLY);

    /// <summary>The chance, each time an Esper comes to a shrine with Sense on, that the fleet's scout goes by underneath. 0 turns it off.</summary>
    public static readonly CVarDef<float> ShrineScoutChance =
        CVarDef.Create("wg.psionics.shrine.scout_chance", 0.15f, CVar.SERVERONLY);

    /// <summary>The chance each minute that an empty sensor floor lights under nobody, while somebody can see it. 0 turns it off.</summary>
    public static readonly CVarDef<float> FloorVisitChance =
        CVarDef.Create("wg.psionics.floor_visit_chance", 0.04f, CVar.SERVERONLY);

    /// <summary>Whether the silence of a power also shows as a ripple at the edge of the screen.</summary>
    public static readonly CVarDef<bool> TellVisual =
        CVarDef.Create("wg.psionics.tell_visual", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether what they hold floats just off their hands, while they play an Esper.</summary>
    public static readonly CVarDef<bool> FloatingHands =
        CVarDef.Create("wg.psionics.floating_hands", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether an Esper's own burn runs across their screen in cracks of colour.</summary>
    public static readonly CVarDef<bool> BleedVisual =
        CVarDef.Create("wg.psionics.bleed_visual", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether an Esper's ears ring, and the world is quieter, after a great power.</summary>
    public static readonly CVarDef<bool> RingingEars =
        CVarDef.Create("wg.psionics.ringing_ears", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}
