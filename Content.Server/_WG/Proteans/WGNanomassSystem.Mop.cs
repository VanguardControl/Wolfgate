using Content.Shared._WG.Proteans;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Fluids;
using Content.Shared.Interaction;

namespace Content.Server._WG.Proteans;

public sealed partial class WGNanomassSystem
{
    /// <summary>A mop, or anything else that soaks up spills, cleans slurry away over a moment.</summary>
    private void OnSlurryInteractUsing(Entity<WGProteanSlurryComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<AbsorbentComponent>(args.Used))
            return;

        args.Handled = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.MopDelay,
            new WGProteanMopDoAfterEvent(), ent, target: ent, used: args.Used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    /// <summary>Mopped slurry is gone, and its mass with it.</summary>
    private void OnSlurryMopped(Entity<WGProteanSlurryComponent> ent, ref WGProteanMopDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-protean-slurry-mopped"), ent, args.User);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low,
            $"{ToPrettyString(args.User):user} mopped up slurry holding {ent.Comp.Mass:F1} mass");
        ent.Comp.Mass = 0f;
        QueueDel(ent);
    }
}
