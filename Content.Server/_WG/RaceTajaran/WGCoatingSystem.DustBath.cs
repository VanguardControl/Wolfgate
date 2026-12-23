using Content.Shared._WG.Liquids;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;

namespace Content.Server._WG.Liquids;

public sealed partial class WGCoatingSystem
{
    /// <summary>
    /// Rubs blood that is still fresh, or water, off a body's own skin or fur. What it wears isn't touched. Dried blood,
    /// acid, fuel and whatever else was mixed into the blood stay, and so do prints, DNA and bloody soles: this is a look,
    /// not a wash.
    /// </summary>
    public bool RubOffFresh(EntityUid body)
    {
        if (XenoAcid(body) || HasComp<WGAcidFilmComponent>(body) || !TryComp<WGCoatingComponent>(body, out var coat))
            return false;

        var mark = coat.Own;
        var rest = coat.Mixed;
        if (mark.Coverage <= 0f || mark.Finish is not (WGFinish.Blood or WGFinish.Water) || mark.WetUntil <= _time.CurTime
            || coat.IgnitionHeat > 0f && rest.Coverage <= 0f)
            return false;

        coat.Reagent = rest.Coverage > 0f ? coat.MixedReagent : null;
        coat.Own = rest.Coverage > 0f ? rest with { Seed = mark.Seed, WetUntil = mark.WetUntil } : default;
        Refresh(body);
        return true;
    }

    /// <summary>Keeps count of what isn't blood as a new coating joins the one that is there.</summary>
    private static void NoteDeposit(WGCoatingComponent coat, WGStain old, WGStain added, string? reagent)
    {
        if (old.Coverage <= 0f || Fades(old.Finish))
        {
            coat.Mixed = default;
            coat.MixedReagent = null;
        }

        if (added.Finish != WGFinish.Blood && !Fades(added.Finish))
            Mix(coat, added, reagent);
    }

    /// <summary>The same for the other chemicals in a splash that was mostly blood.</summary>
    private void NoteMixture(EntityUid target, Solution mixture)
    {
        if (!TryComp<WGCoatingComponent>(Surface(target), out var coat))
            return;

        foreach (var (id, amount) in mixture.Contents)
        {
            var finish = Chemistry.Reagents.GetValueOrDefault(id.Prototype)?.Finish ?? WGFinish.Stain;
            if (finish != WGFinish.Blood && !Fades(finish) && _proto.TryIndex<ReagentPrototype>(id.Prototype, out var reagent))
                Mix(coat, new WGStain(reagent.SubstanceColor.WithAlpha(1f), finish, amount.Float() / 18f, 0f, default), id.Prototype);
        }
    }

    /// <summary>The larger part gives its look, and the coverage adds up.</summary>
    private static void Mix(WGCoatingComponent coat, WGStain added, string? reagent)
    {
        var total = Math.Min(1f, coat.Mixed.Coverage + added.Coverage);
        if (added.Coverage >= coat.Mixed.Coverage)
        {
            coat.Mixed = added;
            coat.MixedReagent = reagent;
        }

        coat.Mixed = coat.Mixed with { Coverage = total };
    }

    /// <summary>A wash takes the same share of everything in a stain.</summary>
    private static void NoteWash(WGCoatingComponent coat, float left)
    {
        coat.Mixed = left <= 0f ? default : coat.Mixed with { Coverage = coat.Mixed.Coverage * left / coat.Own.Coverage };
        if (left <= 0f)
            coat.MixedReagent = null;
    }
}