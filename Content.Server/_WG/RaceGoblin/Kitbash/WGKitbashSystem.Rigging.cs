using System.Linq;
using Content.Shared._WG.RaceGoblin.Kitbash;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceGoblin.Kitbash;

/// <summary>Tools rigged out of rubbish: slow, and good for a few uses.</summary>
public sealed partial class WGKitbashSystem
{
    private static readonly VerbCategory RigCategory = new("wg-rigged-verb-category", null);

    private void InitializeRigging()
    {
        SubscribeLocalEvent<WGKitbasherComponent, WGRigToolDoAfterEvent>(OnRigged);
        SubscribeLocalEvent<WGRiggedToolComponent, SharedToolSystem.ToolDoAfterEvent>(OnRiggedToolDone);
        SubscribeLocalEvent<WGRiggedToolComponent, WGToolUsedEvent>(OnRiggedToolUsed);
        SubscribeLocalEvent<WGRiggedToolComponent, GetVerbsEvent<Verb>>(OnRiggedVerbs);
        SubscribeLocalEvent<WGRiggedToolComponent, WGTakeApartDoAfterEvent>(OnRiggedApart);
        SubscribeLocalEvent<WGRiggedToolComponent, ExaminedEvent>(OnRiggedExamined);
    }

    private void AddRigVerbs(Entity<WGKitbasherComponent> ent, GetVerbsEvent<InnateVerb> args)
    {
        var scrap = args.Target;
        foreach (var tool in ent.Comp.Rigged)
        {
            if (!_prototypes.TryIndex(tool, out var prototype))
                continue;

            args.Verbs.Add(new InnateVerb
            {
                Category = RigCategory,
                Text = prototype.Name,
                Message = Loc.GetString("wg-rigged-verb-message", ("count", ent.Comp.Scraps)),
                Act = () => TryStartRigging(ent, scrap, tool),
            });
        }
    }

    /// <summary>Has a goblin start on a tool, beginning with one piece of rubbish and adding whatever else is in reach.</summary>
    public bool TryStartRigging(Entity<WGKitbasherComponent> ent, EntityUid scrap, EntProtoId tool)
    {
        if (!ent.Comp.Rigged.Contains(tool)
            || Refuse(ent, _body.Refusal(ent))
            || Refuse(ent, _scraps.Refusal(scrap), scrap)
            || Refuse(ent, _scraps.InReach(ent, scrap).Count < ent.Comp.Scraps ? "wg-rigged-too-little" : null)
            || !StartWork(ent, ent.Comp.RigTime, new WGRigToolDoAfterEvent(tool), scrap))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-rigged-start"), ent, ent);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        return true;
    }

    private void OnRigged(Entity<WGKitbasherComponent> ent, ref WGRigToolDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !ent.Comp.Rigged.Contains(args.Tool))
            return;

        args.Handled = true;
        var pieces = _scraps.InReach(ent, args.Target).Take(ent.Comp.Scraps).ToList();
        if (Refuse(ent, _body.Refusal(ent)) || Refuse(ent, pieces.Count < ent.Comp.Scraps ? "wg-rigged-too-little" : null))
            return;

        var made = SpawnAtPosition(args.Tool, Transform(ent).Coordinates);
        var container = _containers.EnsureContainer<Container>(made, WGRiggedToolComponent.Scraps);
        if (!pieces.All(piece => _scraps.TakeInto(ent, piece, container)))
        {
            // Something is stuck to their hands. Everything goes back.
            foreach (var piece in container.ContainedEntities.ToArray())
            {
                TurnOut(made, piece, container, ent);
            }

            QueueDel(made);
            Refuse(ent, "wg-kitbash-stuck");
            return;
        }

        _quirks.Give(made);
        _hands.PickupOrDrop(ent, made);
        _popup.PopupEntity(Loc.GetString("wg-rigged-done", ("tool", made)), ent, ent);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):actor} rigged {ToPrettyString(made):tool} out of rubbish");
    }

    #region Wear

    private void OnRiggedToolDone(Entity<WGRiggedToolComponent> ent, ref SharedToolSystem.ToolDoAfterEvent args)
    {
        if (!args.Cancelled && Wear(ent))
            FallToBits(ent, args.User);
    }

    private void OnRiggedToolUsed(Entity<WGRiggedToolComponent> ent, ref WGToolUsedEvent args)
    {
        if (Wear(ent))
            FallToBits(ent, args.User);
    }

    /// <summary>Takes one use off a rigged tool. True when that was the last.</summary>
    private bool Wear(Entity<WGRiggedToolComponent> ent)
    {
        if (ent.Comp.Uses <= 0)
            return false;

        ent.Comp.Uses--;
        return ent.Comp.Uses == 0;
    }

    private void FallToBits(Entity<WGRiggedToolComponent> ent, EntityUid? user)
    {
        _popup.PopupEntity(Loc.GetString("wg-rigged-broke", ("tool", ent.Owner)), user ?? ent.Owner, PopupType.Medium);
        _audio.PlayPvs(ent.Comp.BreakSound, _transform.GetMoverCoordinates(ent));
        LetGo(ent, user);
        GiveBackScraps(ent, null);
        QueueDel(ent);
    }

    /// <summary>
    /// Turns out the rubbish a rigged tool was made of. Once it has been used, one piece is ruined, so taking a worn tool
    /// apart and rigging it again always costs fresh rubbish.
    /// </summary>
    private void GiveBackScraps(Entity<WGRiggedToolComponent> ent, EntityUid? user)
    {
        if (!_containers.TryGetContainer(ent, WGRiggedToolComponent.Scraps, out var container))
            return;

        var pieces = container.ContainedEntities.ToList();
        if (ent.Comp.Uses < ent.Comp.MaxUses && pieces.Count > 0)
            pieces.RemoveAt(pieces.Count - 1);

        foreach (var piece in pieces)
        {
            TurnOut(ent, piece, container, user);
        }
    }

    #endregion

    private void OnRiggedVerbs(Entity<WGRiggedToolComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        AddApartVerb(ent, args);
    }

    private void OnRiggedApart(Entity<WGRiggedToolComponent> ent, ref WGTakeApartDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || EntityManager.IsQueuedForDeletion(ent))
            return;

        args.Handled = true;
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(args.User):actor} took {ToPrettyString(ent.Owner):tool} apart");
        LetGo(ent, args.User);
        GiveBackScraps(ent, args.User);
        QueueDel(ent);
    }

    private void OnRiggedExamined(Entity<WGRiggedToolComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-rigged-examine", ("uses", ent.Comp.Uses)));
    }
}
