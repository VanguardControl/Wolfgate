using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Chat.Systems;
using Content.Server.Medical;
using Content.Shared._WG.Allergies;
using Content.Shared.Atmos;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Allergies;

/// <summary>
/// Runs allergic reactions. An allergen in the blood builds the reaction and leaves histamine; diphenhydramine ends it,
/// and epinephrine holds a swollen airway open.
/// </summary>
public sealed partial class WGAllergySystem : EntitySystem
{
    private const string Histamine = "Histamine";
    private const string Antihistamine = "Diphenhydramine";
    private const string AirwayDrug = "Epinephrine";
    private const string SneezeEmote = "Sneeze";

    /// <summary>Seconds between ticks. Only characters with an allergy are walked.</summary>
    private const float TickSeconds = 2f;

    /// <summary>Seconds a full reaction takes to build, to ease once the allergen is gone, and to end on an antihistamine.</summary>
    private const float BuildSeconds = 60f;
    private const float EaseSeconds = 60f;
    private const float TreatedSeconds = 15f;

    /// <summary>A severe allergy instead shuts the airway this many seconds in, and sooner from a big dose.</summary>
    private const float SevereShutSeconds = 20f;
    private const float BigDoseShutSeconds = 10f;

    /// <summary>Units of allergen that make a severe reaction run twice as fast.</summary>
    private static readonly FixedPoint2 BigDose = 20;

    /// <summary>Seconds a shut airway lasts, however soon the allergen is gone. An antihistamine ends it sooner.</summary>
    private const float AttackSeconds = 180f;

    /// <summary>The reaction each stage starts at.</summary>
    private const float HivesAt = 0.15f;
    private const float SickAt = 0.4f;
    private const float AirwayAt = 0.75f;

    /// <summary>Room for the sum of a tick's worth of reaction falling a hair short of a threshold.</summary>
    private const float Rounding = 0.001f;

    /// <summary>Most histamine a reaction leaves in the blood, well under the 45 units where it poisons.</summary>
    private static readonly FixedPoint2 HistamineCap = 10;

    private const float ItchChance = 0.12f;
    private const float SneezeChance = 0.08f;
    private const float VomitChance = 0.06f;

    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VomitSystem _vomit = default!;

    private TimeSpan _nextTick;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAllergyComponent, InhaleLocationEvent>(OnInhale, after: new[] { typeof(InternalsSystem) });
        SubscribeLocalEvent<WGAllergyComponent, ExaminedEvent>(OnExamined);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextTick)
            return;

        _nextTick = _timing.CurTime + TimeSpan.FromSeconds(TickSeconds);
        var query = EntityQueryEnumerator<WGAllergyComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            Tick((uid, comp), TickSeconds);
        }
    }

    /// <summary>How far a body's reaction has got.</summary>
    public WGAllergyStage GetStage(EntityUid body) => CompOrNull<WGAllergyComponent>(body)?.Stage ?? WGAllergyStage.None;

    /// <summary>True while a swollen airway keeps the body from drawing breath.</summary>
    public bool AirwayShut(WGAllergyComponent comp) => comp.Stage == WGAllergyStage.Airway && !comp.AirwayHeld;

    /// <summary>Moves one body's reaction on by <paramref name="seconds"/>.</summary>
    public void Tick(Entity<WGAllergyComponent> ent, float seconds)
    {
        var (uid, comp) = ent;
        if (_mobState.IsDead(uid) ||
            !TryComp<BloodstreamComponent>(uid, out var blood) ||
            !_solutions.TryGetSolution(uid, blood.ChemicalSolutionName, out _, out var chemicals))
        {
            comp.Reaction = 0f;
            comp.Stage = WGAllergyStage.None;
            comp.AirwaySeconds = 0f;
            comp.Dose = FixedPoint2.Zero;
            return;
        }

        var inBlood = FixedPoint2.Zero;
        var treated = false;
        var held = false;
        var histamine = FixedPoint2.Zero;
        foreach (var (reagent, quantity) in chemicals.Contents)
        {
            if (comp.Allergens.Contains(reagent.Prototype))
                inBlood += quantity;

            switch (reagent.Prototype)
            {
                case Antihistamine:
                    treated = true;
                    break;
                case AirwayDrug:
                    held = true;
                    break;
                case Histamine:
                    histamine += quantity;
                    break;
            }
        }

        // The stomach counts towards the dose: a pill sits there whole before any of it reaches the blood.
        var exposed = inBlood > FixedPoint2.Zero;
        var dose = inBlood + Swallowed(uid, comp);
        if (dose > comp.Dose || dose == FixedPoint2.Zero && comp.Reaction <= 0f)
            comp.Dose = dose;

        if (!exposed && comp.Reaction <= 0f)
            return;

        float change;
        if (treated)
        {
            change = -seconds / TreatedSeconds;
            comp.AirwaySeconds = 0f;
        }
        else if (exposed)
        {
            change = comp.Severity >= WGAllergySeverity.Severe
                ? seconds * AirwayAt / (comp.Dose >= BigDose ? BigDoseShutSeconds : SevereShutSeconds)
                : seconds / BuildSeconds;
        }
        else
        {
            // A shut airway does not ease off until its attack has run.
            change = comp.AirwaySeconds > 0f ? 0f : -seconds / EaseSeconds;
        }

        comp.Reaction = Math.Clamp(comp.Reaction + change, 0f, 1f);
        if (comp.AirwaySeconds > 0f)
        {
            comp.AirwaySeconds -= seconds;
            // The attack is over: with nothing left setting it off, the airway opens now.
            if (comp.AirwaySeconds <= 0f && !exposed)
                comp.Reaction = Math.Min(comp.Reaction, AirwayAt - 2 * Rounding);
        }

        if (exposed && !treated && histamine < HistamineCap)
            _bloodstream.TryAddToChemicals(uid, new Solution(Histamine, FixedPoint2.New(seconds)), blood);

        var shut = AirwayShut(comp);
        var before = comp.Stage;
        SetStage(ent, StageFor(comp));
        if (before != WGAllergyStage.Airway && comp.Stage == WGAllergyStage.Airway && !treated)
            comp.AirwaySeconds = AttackSeconds;

        comp.AirwayHeld = held;
        if (AirwayShut(comp) != shut && HasComp<RespiratorComponent>(uid))
        {
            _popup.PopupEntity(Loc.GetString(shut ? "wg-allergy-airway-open" : "wg-allergy-airway-shut"), uid, uid,
                shut ? PopupType.Medium : PopupType.LargeCaution);
        }

        if (exposed && !treated)
            ShowSymptoms(ent);
    }

    /// <summary>Units of allergen still in a body's stomach.</summary>
    private FixedPoint2 Swallowed(EntityUid uid, WGAllergyComponent comp)
    {
        var total = FixedPoint2.Zero;
        foreach (var stomach in _body.GetBodyOrganEntityComps<StomachComponent>(uid))
        {
            if (!_solutions.TryGetSolution(stomach.Owner, StomachSystem.DefaultSolutionName, out _, out var contents))
                continue;

            foreach (var (reagent, quantity) in contents.Contents)
            {
                if (comp.Allergens.Contains(reagent.Prototype))
                    total += quantity;
            }
        }

        return total;
    }

    private static WGAllergyStage StageFor(WGAllergyComponent comp) => comp.Reaction switch
    {
        >= AirwayAt - Rounding when comp.Severity >= WGAllergySeverity.Severe => WGAllergyStage.Airway,
        >= SickAt when comp.Severity >= WGAllergySeverity.Moderate => WGAllergyStage.Sick,
        >= HivesAt => WGAllergyStage.Hives,
        _ => WGAllergyStage.None,
    };

    private void SetStage(Entity<WGAllergyComponent> ent, WGAllergyStage stage)
    {
        var before = ent.Comp.Stage;
        ent.Comp.Stage = stage;
        var line = stage switch
        {
            WGAllergyStage.Hives when before == WGAllergyStage.None => "wg-allergy-hives",
            WGAllergyStage.Sick when before < WGAllergyStage.Sick => "wg-allergy-sick",
            WGAllergyStage.None when before != WGAllergyStage.None => "wg-allergy-over",
            _ => null,
        };

        if (line != null)
            _popup.PopupEntity(Loc.GetString(line), ent, ent, stage == WGAllergyStage.None ? PopupType.Small : PopupType.MediumCaution);
    }

    private void ShowSymptoms(Entity<WGAllergyComponent> ent)
    {
        if (ent.Comp.Stage == WGAllergyStage.None)
            return;

        if (_random.Prob(ItchChance))
            _popup.PopupEntity(Loc.GetString($"wg-allergy-itch-{_random.Next(1, 4)}"), ent, ent);

        if (_random.Prob(SneezeChance))
            _chat.TryEmoteWithChat(ent, SneezeEmote);

        if (ent.Comp.Stage >= WGAllergyStage.Sick && _random.Prob(VomitChance))
            _vomit.Vomit(ent, -10f, -10f);
    }

    /// <summary>A shut airway draws nothing, whether from the room or a tank, so the body suffocates as in bad air.</summary>
    private void OnInhale(Entity<WGAllergyComponent> ent, ref InhaleLocationEvent args)
    {
        if (AirwayShut(ent.Comp))
            args.Gas = GasMixture.SpaceGas;
    }

    private void OnExamined(Entity<WGAllergyComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.Stage == WGAllergyStage.None)
            return;

        args.PushMarkup(Loc.GetString(
            ent.Comp.Stage == WGAllergyStage.Airway ? "wg-allergy-examine-airway" : "wg-allergy-examine-hives",
            ("target", Identity.Entity(ent, EntityManager))));
    }
}
