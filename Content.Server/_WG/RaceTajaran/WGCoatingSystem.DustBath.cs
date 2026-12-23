using Content.Shared._WG.Liquids;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;

namespace Content.Server._WG.Liquids;

public sealed partial class WGCoatingSystem
{
    /// <summary>How long new blood stays wet, as <see cref="Deposit"/> has it.</summary>
    private static readonly TimeSpan BloodDries = TimeSpan.FromSeconds(35);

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
        if (mark.Coverage <= 0f || mark.Finish is not (WGFinish.Blood or WGFinish.Water)
            || (mark.Finish == WGFinish.Blood ? coat.FreshUntil : mark.WetUntil) <= _time.CurTime
            || coat.IgnitionHeat > 0f && rest.Coverage <= 0f)
            return false;

        coat.Reagent = rest.Coverage > 0f ? coat.MixedReagent : null;
        coat.Own = rest.Coverage > 0f ? rest with { Seed = mark.Seed, WetUntil = mark.WetUntil } : default;
        Refresh(body);
        return true;
    }

    /// <summary>
    /// Keeps count of what isn't blood, and of when the blood dries, as a new coating joins the one that is there. Blood passed
    /// on by contact is as old as it was, which <see cref="NoteTransfer"/> sees to.
    /// </summary>
    private void NoteDeposit(WGCoatingComponent coat, WGStain old, WGStain added, string? reagent, bool transferred)
    {
        if (old.Coverage <= 0f || Fades(old.Finish))
        {
            coat.Mixed = default;
            coat.MixedReagent = null;
            coat.FreshUntil = default;
        }

        if (added.Finish == WGFinish.Blood)
        {
            if (!transferred)
                coat.FreshUntil = _time.CurTime + BloodDries;
        }
        else if (!Fades(added.Finish))
            Mix(coat, added, reagent);
    }

    /// <summary>A share of a blood stain has rubbed off on someone: the same share of what is mixed into it goes along.</summary>
    private void NoteTransfer(EntityUid target, WGCoatingComponent source, float share)
    {
        if (!TryComp<WGCoatingComponent>(Surface(target), out var coat))
            return;

        if (source.FreshUntil > coat.FreshUntil)
            coat.FreshUntil = source.FreshUntil;
        if (source.Mixed.Coverage > 0f)
            Mix(coat, source.Mixed with { Coverage = source.Mixed.Coverage * share }, source.MixedReagent);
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