using System.Linq;
using Content.Server.Administration.Logs;
using Content.Shared._Impstation.Thaven;
using Content.Shared._Impstation.Thaven.Components;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.RaceThaven.Moods;
using Content.Shared.Database;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Robust.Shared.Player;

namespace Content.Server._Impstation.Thaven;

public sealed partial class ThavenMoodsSystem
{
    [Dependency] private GenitalConsentSystem _wgConsent = default!;
    [Dependency] private IAdminLogManager _wgAdminLog = default!;

    /// <summary>How many Moods of its own a Thaven has, chosen and rolled together.</summary>
    public const int OwnMoods = 2;

    private int _wgLastMoodId;

    /// <summary>A Thaven's Moods from one source. The shared ones are not among them.</summary>
    public List<ThavenMood> GetMoods(Entity<ThavenMoodsBoundComponent?> ent, ThavenMoodSource source)
    {
        return Resolve(ent, ref ent.Comp, false) ? ent.Comp.Moods.Where(mood => mood.Source == source).ToList() : new List<ThavenMood>();
    }

    /// <summary>Takes one Mood away by its <see cref="ThavenMood.Id"/>. False if the Thaven doesn't have it.</summary>
    public bool RemoveMood(Entity<ThavenMoodsBoundComponent?> ent, int id, bool notify = true)
    {
        if (id == 0 || !Resolve(ent, ref ent.Comp, false) || ent.Comp.Moods.RemoveAll(mood => mood.Id == id) == 0)
            return false;

        WgMoodsChanged(ent, ent.Comp);
        if (notify)
            NotifyMoodChange((ent.Owner, ent.Comp));

        UpdateBUIState(ent, ent.Comp);
        return true;
    }

    /// <summary>
    /// Rolls what is missing of the two Moods a Thaven has of its own: one that asks for something and one that holds
    /// something back, leaving out the kind a chosen Mood already is.
    /// </summary>
    public void FillOwnMoods(Entity<ThavenMoodsBoundComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        foreach (var dataset in new[] { YesAndDataset, NoAndDataset })
        {
            var own = ent.Comp.Moods.Where(mood => mood.Source is ThavenMoodSource.Chosen or ThavenMoodSource.Rolled).ToList();
            if (own.Count >= OwnMoods)
                return;

            var kind = _proto.Index(dataset).Values;
            if (own.Any(mood => kind.Contains(mood.ProtoId.Id)))
                continue;

            if (TryPick(dataset, out var picked, GetActiveMoods(ent, ent.Comp), null, GetMindDepartment(ent)))
                TryAddMood(ent, picked, ent.Comp, true, false);
        }
    }

    /// <summary>
    /// Lets one rolled Mood go for another of the same kind, drawn from those that fit the rest. False if it isn't a rolled one
    /// or nothing else fits.
    /// </summary>
    public bool TrySwapRolled(Entity<ThavenMoodsBoundComponent?> ent, int id)
    {
        if (!Resolve(ent, ref ent.Comp, false)
            || ent.Comp.Moods.Find(mood => mood.Id == id && mood.Source == ThavenMoodSource.Rolled) is not { } old)
            return false;

        var rest = GetActiveMoods(ent, ent.Comp).Where(mood => mood != old).ToList();
        var ruledOut = GetConflicts(rest);
        ruledOut.Add(old.ProtoId.Id);
        var dataset = _proto.Index(NoAndDataset).Values.Contains(old.ProtoId.Id) ? NoAndDataset : YesAndDataset;
        if (!TryPick(dataset, out var picked, rest, ruledOut, GetMindDepartment(ent)))
            return false;

        RemoveMood(ent, id, false);
        AddMood(ent, RollMood(picked), ent.Comp);
        return true;
    }

    /// <summary>
    /// Gives a body a Mood its character chose. The traits have ruled out a third and a contradicting one by now, and an old
    /// save that slips through is stopped here.
    /// </summary>
    private void OnMoodChosen(Entity<ThavenMoodsBoundComponent> ent, ref WGMoodChosenEvent args)
    {
        if (!_proto.TryIndex(args.Mood, out var mood) || GetMoods(ent.AsNullable(), ThavenMoodSource.Chosen).Count >= OwnMoods
            || GetConflicts(ent.Comp.Moods).Contains(mood.ID) || GetMoodProtoSet(ent.Comp.Moods).Overlaps(mood.Conflicts))
            return;

        AddMood(ent, RollMood(mood, ThavenMoodSource.Chosen), ent.Comp, false);
    }

    /// <summary>Whether a player may be given a Mood from the adult lists: only one with Adult content on.</summary>
    private bool WgMayRollFrom(EntityUid uid, string dataset)
    {
        return dataset != HornyDataset.Id && dataset != HornyWildcardDataset.Id
               || HasComp<HornyMoodsTargetComponent>(uid) && _wgConsent.CanAffect(uid);
    }

    /// <summary>Puts a wild Mood on top of the others. False if none fits.</summary>
    private bool WgTryAddWildMood(EntityUid uid, ThavenMoodsBoundComponent comp)
    {
        return TryAddRandomMood(uid, WgMayRollFrom(uid, HornyWildcardDataset) ? HornyWildcardDataset : WildcardDataset, comp, ThavenMoodSource.Wild);
    }

    /// <summary>Gives new Moods their number, and has the mark of an emag come and go with a wild Mood.</summary>
    private void WgMoodsChanged(EntityUid uid, ThavenMoodsBoundComponent comp)
    {
        // Moods that come back from disk may have numbers from before a restart.
        foreach (var mood in comp.Moods)
        {
            _wgLastMoodId = Math.Max(_wgLastMoodId, mood.Id);
        }

        foreach (var mood in comp.Moods)
        {
            if (mood.Id == 0)
                mood.Id = ++_wgLastMoodId;
        }

        if (comp.Moods.All(mood => mood.Source != ThavenMoodSource.Wild))
        {
            RemComp<EmaggedComponent>(uid);
            return;
        }

        var emagged = EnsureComp<EmaggedComponent>(uid);
        if ((emagged.EmagType & EmagType.Interaction) != 0)
            return;

        emagged.EmagType |= EmagType.Interaction;
        Dirty(uid, emagged);
    }

    /// <summary>
    /// Takes over what staff wrote in the editor. A Mood that was there before stays what it was, with its new words, and
    /// anything new counts as written by staff. <paramref name="shown"/> are the numbers of the Moods the editor was filled
    /// with: one that has gone since stays gone, and one that has come since stays.
    /// </summary>
    public void SaveEdited(EntityUid uid, List<ThavenMood> edited, IReadOnlyCollection<int> shown, ICommonSession staff)
    {
        if (!TryComp<ThavenMoodsBoundComponent>(uid, out var comp))
            return;

        var moods = new List<ThavenMood>();
        foreach (var mood in edited)
        {
            if (mood.Id == 0)
            {
                moods.Add(new ThavenMood { MoodName = mood.MoodName, MoodDesc = mood.MoodDesc, Source = ThavenMoodSource.Staff });
                continue;
            }

            if (comp.Moods.Find(old => old.Id == mood.Id) is not { } known || moods.Contains(known))
                continue;

            known.MoodName = mood.MoodName;
            known.MoodDesc = mood.MoodDesc;
            moods.Add(known);
        }

        moods.AddRange(comp.Moods.Where(mood => !shown.Contains(mood.Id) && !moods.Contains(mood)).ToList());
        var lifted = comp.Moods.Where(mood => mood.Source == ThavenMoodSource.Oath && !moods.Contains(mood)).Select(mood => mood.Id).ToList();
        SetMoods(uid, moods, comp);
        foreach (var id in lifted)
        {
            var ev = new WGOathLiftedEvent(id);
            RaiseLocalEvent(ref ev);
        }

        var written = string.Join("; ", moods.Select(mood => mood.GetLocName() + ": " + mood.GetLocDesc()));
        _wgAdminLog.Add(LogType.Action, LogImpact.Medium, $"{staff:player} set the Moods of {ToPrettyString(uid):target} to: {written}");
    }
}

/// <summary>Broadcast when staff took an oath off a Thaven, so that nothing gives it back.</summary>
[ByRefEvent]
public readonly record struct WGOathLiftedEvent(int MoodId);
