using System.Linq;
using Content.Client._WG.Psionics.Wheel;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Psionics.Mind;

/// <summary>What the mind says: an impression, and under it the same thing in plain words.</summary>
public sealed partial class WGPsionicMindSystem
{
    /// <summary>Lines there are of each kind of impression, so two machines side by side need not say the same.</summary>
    private const int Variants = 3;

    private const float SayEvery = 0.2f;

    private (string Impression, string Plain) _message;
    private float _messageFor;
    private float _sayIn;

    /// <summary>What the mind is saying at the moment.</summary>
    public string Impression { get; private set; } = string.Empty;

    internal string PlainWords { get; private set; } = string.Empty;

    /// <summary>Whether something is being said that isn't about where the pointer is.</summary>
    private bool Speaking => _messageFor > 0f;

    /// <summary>Says something for a while, whatever the pointer is on.</summary>
    private void Say(string impression, string plain, float seconds = 3.6f)
    {
        _message = (impression, plain);
        _messageFor = seconds;
        _sayIn = 0f;
    }

    /// <summary>Drops what was being said, as the pointer has found something else.</summary>
    private void Hush()
    {
        _messageFor = 0f;
        _sayIn = 0f;
    }

    private void UpdateSaying(float seconds)
    {
        _messageFor -= seconds;
        _sayIn -= seconds;
        if (_sayIn > 0f)
            return;

        _sayIn = SayEvery;
        if (_messageFor > 0f)
            (Impression, PlainWords) = _message;
        else if (!State.Shut || LocalPsion is not { } psion)
            (Impression, PlainWords) = (string.Empty, string.Empty);
        else if (Hot != null)
            (Impression, PlainWords) = Tell(Hot, psion);
        else if (Find(Selected) is { } glyph)
            (Impression, PlainWords) = Tell(glyph, psion);
        else
            (Impression, PlainWords) = Rest(psion);
    }

    private (string, string) Tell(WGMindSpot spot, WGPsionComponent psion)
    {
        switch (spot.Kind)
        {
            case WGMindSpotKind.Body:
                return State.Place == WGMindPlace.Habits
                    ? Rest(psion)
                    : (Loc.GetString("wg-mind-you"), Loc.GetString(State.Place == WGMindPlace.Self ? "wg-mind-you-habits" : "wg-mind-you-powers"));
            case WGMindSpotKind.Power when spot.Glyph is { } glyph:
                return Tell(glyph, psion);
            case WGMindSpotKind.Contact:
                return (Feel(spot), Loc.GetString("wg-mind-contact", ("name", Name(spot.Entity)), ("bands", Bands(spot)), ("tiles", Tiles(spot))));
            case WGMindSpotKind.Person:
                var state = CompOrNull<MobStateComponent>(spot.Entity)?.CurrentState ?? MobState.Alive;
                return (Loc.GetString(state switch
                {
                    MobState.Critical => "wg-mind-person-critical",
                    MobState.Dead => "wg-mind-person-dead",
                    _ => $"wg-mind-person-{Variant(spot.Entity)}",
                }), Loc.GetString("wg-mind-person", ("name", Identity.Name(spot.Entity, EntityManager)), ("tiles", Tiles(spot))));
            case WGMindSpotKind.Esper:
                return (Loc.GetString(spot.Hollow ? "wg-mind-esper-sunk" : "wg-mind-esper"),
                    Loc.GetString(spot.Hollow ? "wg-mind-esper-sunk-plain" : "wg-mind-esper-plain", ("tiles", Tiles(spot))));
            case WGMindSpotKind.Mind:
                var mood = ((WGPsionicMindState) (spot.Index % 8)).ToString().ToLowerInvariant();
                return (Loc.GetString($"wg-mind-mind-{mood}"),
                    Loc.GetString("wg-mind-mind-plain", ("mood", mood), ("tiles", Tiles(spot)), ("marked", spot.Marked ? "yes" : "no")));
            case WGMindSpotKind.Echo:
                var kind = ((WGUndertowRippleKind) (spot.Index % 8)).ToString().ToLowerInvariant();
                return (Loc.GetString($"wg-mind-echo-{kind}"), Loc.GetString($"wg-mind-echo-{kind}-plain", ("tiles", Tiles(spot))));
            case WGMindSpotKind.Rank:
                return (Loc.GetString($"wg-psionics-rank-line-{spot.Index}"), Loc.GetString(
                    spot.Index <= psion.Rank ? "wg-mind-rank-behind" :
                    spot.Index > psion.Rank + 1 ? "wg-mind-rank-far" :
                    psion.TrialReady ? "wg-mind-rank-ready" : "wg-mind-rank-next",
                    ("rank", spot.Index), ("experience", psion.Experience.ToString("0.#"))));
            case WGMindSpotKind.Shrine when spot.Entity.Valid:
                return (Loc.GetString("wg-mind-shrine-here"),
                    Touches(spot.Entity) ? Loc.GetString("wg-mind-shrine-touch") : Loc.GetString("wg-mind-shrine-away", ("tiles", Tiles(spot))));
            case WGMindSpotKind.Shrine:
                return (Loc.GetString(psion.TrialReady || psion.Pulled ? "wg-mind-shrine" : "wg-mind-shrine-quiet"), TheWay(psion));
            case WGMindSpotKind.Lantern:
                return (Loc.GetString("wg-mind-lantern"), TheWay(psion));
            case WGMindSpotKind.Hue:
                return (Loc.GetString($"wg-mind-hue-{Hues[spot.Index].Key}"), Loc.GetString("wg-mind-hue"));
            default:
                return Rest(psion);
        }
    }

    /// <summary>How far off the nearest shrine is, and which way.</summary>
    private string TheWay(WGPsionComponent psion)
    {
        if (psion.ShrineAt is not { } at || _owner is not { } owner)
            return Loc.GetString("wg-mind-shrine-nowhere");

        var to = at - _transform.GetWorldPosition(owner);
        var away = to.Length();
        return Loc.GetString(psion.Pulled ? "wg-mind-shrine-waiting" : "wg-mind-shrine-way",
            ("metres", (int) (away < 100f ? MathF.Round(away) : MathF.Round(away / 10f) * 10f)),
            ("way", Loc.GetString("wg-mind-way", ("way", to.GetDir().ToString().ToLowerInvariant()))));
    }

    private (string, string) Tell(WGMindGlyph glyph, WGPsionComponent psion)
    {
        if (glyph.Power is not { } power)
            return (Loc.GetString("wg-mind-unearned"), Loc.GetString("wg-mind-unearned-plain"));

        var name = Loc.GetString(power.Name);
        _view.Psion = psion;
        if (_view.Jammed(power))
            return (Loc.GetString("wg-mind-refused"), Join(name, Loc.GetString($"wg-mind-jam-{WGEsperInterference.Key(psion.Interference)}")));
        if (Burnt(psion, power))
            return (Loc.GetString("wg-mind-refused"), Join(name, Burnout(psion)));
        if (psion.Chrome)
            return (Loc.GetString("wg-mind-refused"), Join(name, Loc.GetString("wg-mind-chrome-plain")));
        if (glyph.Cooling > 0f)
            return (Loc.GetString("wg-mind-cooling"), Loc.GetString("wg-mind-cooling-plain", ("name", name), ("seconds", glyph.CoolingSeconds)));

        var cost = _view.Cost(power);
        if (_view.Pay(power, out _, out var borrowed) == WGPsionicWheelPay.Short)
            return (Loc.GetString("wg-mind-short"), Loc.GetString("wg-mind-short-plain", ("name", name), ("cost", cost), ("holds", psion.Holds)));

        var price = Loc.GetString(power.SpendsAll ? "wg-psionics-wheel-cost-all" : power.SpendsAllOnSpot ? "wg-psionics-wheel-cost-all-spot"
            : cost <= 0 ? "wg-psionics-wheel-cost-free" : "wg-psionics-wheel-cost", ("cost", cost));
        if (borrowed > 0)
            price = Loc.GetString("wg-psionics-wheel-joined", ("first", price), ("second", Loc.GetString("wg-psionics-wheel-borrow", ("borrowed", borrowed))));
        if (psion.Practice.TryGetValue(power.ID, out var left))
            price = Loc.GetString("wg-psionics-wheel-joined", ("first", price), ("second", Loc.GetString("wg-psionics-wheel-practice", ("left", left))));
        var feeling = Loc.TryGetString($"wg-mind-power-{power.ID}", out var line) ? line : name;
        return (feeling, Loc.GetString("wg-mind-power", ("name", name), ("price", price), ("description", Loc.GetString(power.Description))));
    }

    /// <summary>What it is like here when the pointer rests on nothing: the most pressing thing first.</summary>
    private (string, string) Rest(WGPsionComponent psion)
    {
        if (State.Place == WGMindPlace.Under)
            return Depth(psion);
        if (State.Place == WGMindPlace.Habits)
            return (Loc.GetString("wg-mind-you"), Loc.GetString("wg-mind-habits"));

        if (psion.Chrome)
            return (Loc.GetString("wg-mind-chrome"), Loc.GetString("wg-mind-chrome-plain"));
        if (psion.BurnoutRemaining > 0f)
            return (Loc.GetString("wg-mind-burnout"), Burnout(psion));
        if (psion.StilledUntil > _timing.CurTime)
            return (Loc.GetString("wg-mind-stilled"), Loc.GetString("wg-mind-stilled-plain"));
        if (psion.Interference != WGEsperInterferenceLevel.Off)
            return (Loc.GetString("wg-mind-jam"), Loc.GetString($"wg-mind-jam-{WGEsperInterference.Key(psion.Interference)}"));

        var held = Loc.GetString("wg-mind-focus", ("holds", psion.Holds), ("max", psion.UsableCapacity));
        if (State.Place == WGMindPlace.Self)
        {
            if (psion.OverdrawArmed)
                return (Loc.GetString("wg-mind-armed"), Loc.GetString("wg-mind-armed-plain"));
            if (psion.Debt > 0)
                return (Loc.GetString("wg-mind-debt"), Join(held, Loc.GetString("wg-mind-debt-plain", ("debt", psion.Debt))));
            if (psion.Strain > 0)
                return (Loc.GetString("wg-mind-strain"), Join(held, Loc.GetString("wg-mind-strain-plain", ("grade", psion.Strain))));
        }

        if (psion.Quiet is WGPsionicQuiet.Loud or WGPsionicQuiet.Dampened)
            return (Loc.GetString("wg-mind-loud"), Join(held, Loc.GetString(psion.Quiet == WGPsionicQuiet.Loud ? "wg-mind-loud-plain" : "wg-mind-dampened-plain")));

        if (State.Place == WGMindPlace.Self)
        {
            if (psion.Still)
                return (Loc.GetString("wg-mind-still"), Join(held, Loc.GetString(psion.DrawRate > 0f ? "wg-mind-still-drawing" : psion.Holds >= psion.UsableCapacity ? "wg-mind-still-full" : "wg-mind-still-waiting")));
            return psion.Holds == 0
                ? (Loc.GetString("wg-mind-empty"), Loc.GetString("wg-mind-empty-plain"))
                : (Loc.GetString("wg-mind-self"), Join(held, Loc.GetString("wg-mind-self-plain")));
        }

        if (_look.Sample is not { } sample)
            return (Loc.GetString("wg-mind-room"), Loc.GetString("wg-field-wait"));
        if (sample.Sheltered)
            return (Loc.GetString("wg-mind-sheltered"), Loc.GetString("wg-field-sheltered"));
        if (sample.Radiation is > 0 and var rads)
            return (Loc.GetString("wg-mind-radiation"), Loc.GetString("wg-mind-radiation-plain", ("level", rads)));
        if (sample.Pain is >= 40 and var pain)
            return (Loc.GetString("wg-mind-pain"), Loc.GetString("wg-mind-pain-plain", ("pain", pain)));
        if (sample.Pressure is < 50 and var thin)
            return (Loc.GetString("wg-mind-thin"), Loc.GetString("wg-mind-thin-plain", ("pressure", thin)));
        if (sample.Radio)
            return (Loc.GetString("wg-mind-radio"), Loc.GetString("wg-mind-radio-plain"));
        if (Listen != WGMindListen.Everything)
            return (Loc.GetString("wg-mind-room"), Loc.GetString("wg-mind-listening", ("what", Loc.GetString($"wg-mind-listen-{Listen.ToString().ToLowerInvariant()}"))));

        return (Loc.GetString("wg-mind-room"), Loc.GetString("wg-mind-room-plain",
            ("pressure", sample.Pressure?.ToString() ?? "0"), ("heat", sample.AirCelsius?.ToString() ?? "none"), ("noise", sample.Airborne)));
    }

    private string Burnout(WGPsionComponent psion)
    {
        return Loc.GetString("wg-mind-burnout-plain", ("seconds", (int) MathF.Ceiling(psion.BurnoutRemaining)));
    }

    private (string, string) Depth(WGPsionComponent psion)
    {
        var line = Loc.GetString(psion.Rank <= 0 ? "wg-mind-latent" : $"wg-psionics-rank-line-{Math.Min(psion.Rank, WGPsionicRanks.Max)}");
        if (psion.Primary == null)
            return (line, Loc.GetString("wg-mind-under-latent"));

        return (line, psion.Secondary == null || psion.SecondaryDepth == 0
            ? Loc.GetString("wg-mind-under-one", ("rank", psion.Rank), ("max", WGPsionicRanks.Max), ("first", Discipline(psion.Primary)), ("a", psion.PrimaryDepth))
            : Loc.GetString("wg-mind-under-two", ("rank", psion.Rank), ("max", WGPsionicRanks.Max), ("first", Discipline(psion.Primary)), ("a", psion.PrimaryDepth),
                ("second", Discipline(psion.Secondary)), ("b", psion.SecondaryDepth)));
    }

    private string Discipline(ProtoId<WGPsionicDisciplinePrototype>? id)
    {
        return id is { } key && _proto.TryIndex(key, out var discipline) ? Loc.GetString(discipline.Name) : string.Empty;
    }

    /// <summary>What a contact feels like: a line of its own for the lab's instruments, or one for the strongest thing about it.</summary>
    private string Feel(WGMindSpot spot)
    {
        var broken = (spot.Bands & (WGFieldBand.Critical | WGFieldBand.Damage)) != 0;
        if (!broken && MetaData(spot.Entity).EntityPrototype?.ID is { } id && Loc.TryGetString($"wg-mind-felt-{id}", out var own))
            return own;

        var kind = (spot.Bands & WGFieldBand.Critical) != 0 ? "critical"
            : (spot.Bands & WGFieldBand.Damage) != 0 ? "damage"
            : (spot.Bands & WGFieldBand.Heat) != 0 ? "heat"
            : (spot.Bands & WGFieldBand.Vibration) != 0 ? "vibration"
            : (spot.Bands & WGFieldBand.Magnetic) != 0 ? "magnetic"
            : "power";
        return Loc.GetString($"wg-mind-{kind}-{Variant(spot.Entity)}");
    }

    private static int Variant(EntityUid uid) => uid.Id % Variants + 1;

    private static readonly (WGFieldBand Band, string Key)[] BandWords =
    {
        (WGFieldBand.Power, "power"), (WGFieldBand.Heat, "heat"), (WGFieldBand.Magnetic, "magnetic"),
        (WGFieldBand.Vibration, "vibration"), (WGFieldBand.Damage, "damage"), (WGFieldBand.Critical, "critical"),
    };

    private string Bands(WGMindSpot spot)
    {
        return string.Join(", ", BandWords.Where(word => (spot.Bands & word.Band) != 0)
            .Select(word => word.Band == WGFieldBand.Power && spot.Strength > 0
                ? Loc.GetString("wg-mind-load", ("level", Loc.GetString($"wg-field-strength-{spot.Strength}")),
                    ("step", spot.Strength), ("max", WGFieldSignature.Steps))
                : Loc.GetString($"wg-mind-band-{word.Key}")));
    }

    private string Name(EntityUid uid) => TryComp(uid, out MetaDataComponent? meta) ? meta.EntityName : string.Empty;

    private int Tiles(WGMindSpot spot) => Math.Max(1, (int) MathF.Round((spot.At - _middle).Length() / 32f));

    private string Join(string first, string second) => Loc.GetString("wg-mind-join", ("first", first), ("second", second));
}
