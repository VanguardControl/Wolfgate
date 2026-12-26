using System.Linq;
using Content.Server.Power.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Wires;

namespace Content.Server._WG.AiCoreCell;

public sealed partial class WGAiCoreCellSystem
{
    /// <summary>Least time between two warnings about one core being unbolted.</summary>
    private static readonly TimeSpan WarningInterval = TimeSpan.FromSeconds(5);

    private void InitializeMoving()
    {
        SubscribeLocalEvent<WGAiCoreCellComponent, PanelChangedEvent>(OnPanelChanged);
        SubscribeLocalEvent<WGAiCoreCellComponent, UnanchorAttemptEvent>(OnUnanchorAttempt);
        SubscribeLocalEvent<WGAiCoreCellComponent, AnchorStateChangedEvent>(OnAnchorChanged);
    }

    /// <summary>The cell comes out only through the open panel, and the AI hears of it being opened.</summary>
    private void OnPanelChanged(Entity<WGAiCoreCellComponent> ent, ref PanelChangedEvent args)
    {
        _slots.SetLock(ent, WGAiCoreCellComponent.Slot, !args.Open);
        if (args.Open)
            Tell(ent, Loc.GetString("wg-ai-core-panel-open"), true);
    }

    /// <summary>Unbolting a core takes longer than any other machine, and the AI and everyone near are warned as it starts.</summary>
    private void OnUnanchorAttempt(Entity<WGAiCoreCellComponent> ent, ref UnanchorAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (ent.Comp.UnboltAccess.Count > 0 && !_access.FindAccessTags(args.User).Any(tag => ent.Comp.UnboltAccess.Contains(tag)))
        {
            args.Cancel();
            _popup.PopupEntity(Loc.GetString("wg-ai-core-no-access"), ent, args.User, PopupType.MediumCaution);
            return;
        }

        args.Delay += ent.Comp.ExtraUnboltTime;
        if (_timing.CurTime < ent.Comp.NextWarning)
            return;

        ent.Comp.NextWarning = _timing.CurTime + WarningInterval;
        _audio.PlayPvs(ent.Comp.UnboltSound, ent);
        Tell(ent, Loc.GetString("wg-ai-core-unbolting", ("user", Identity.Name(args.User, EntityManager))), true);
        _adminLog.Add(LogType.Anchor, LogImpact.Medium, $"{ToPrettyString(args.User):user} started to unbolt the AI core {ToPrettyString(ent):core}");
    }

    private void OnAnchorChanged(Entity<WGAiCoreCellComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (args.Detaching || args.Reanchoring || LifeStage(ent) != EntityLifeStage.MapInitialized)
            return;

        // The cell takes over at once, not at the next look.
        if (TryComp<ApcPowerReceiverComponent>(ent, out var power))
            Look(ent, power, 0f);

        Tell(ent, Loc.GetString(args.Anchored ? "wg-ai-core-bolted" : "wg-ai-core-loose"));
    }
}
