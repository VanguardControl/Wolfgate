using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Jittering;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Pulling the staple: a player Protean stands beside a bonded harness nobody wears for a minute, or six seconds if the
/// Protean inside has collapsed. The harness shakes meanwhile and everyone near is told.
/// </summary>
public sealed partial class WGProteanBondedSystem
{
    [Dependency] private SharedJitteringSystem _jitter = default!;

    private const float PullJitter = 6f;
    private const float PullJitterRate = 6f;

    private void AddStapleVerb(Entity<WGProteanBondedHarnessComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!HasComp<WGProteanWearableComponent>(user) || HasComp<WGProteanDormantComponent>(user) || !CanFree(ent, out _))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-protean-bonded-free-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/eject.svg.192dpi.png")),
            Act = () => StartFree(ent, user),
        });
    }

    /// <summary>Whether the staple can come out: nobody wears the harness and a bonded Protean is in it.</summary>
    public bool CanFree(Entity<WGProteanBondedHarnessComponent> ent, out EntityUid mob)
    {
        mob = default;
        if (CompOrNull<WGProteanHarnessComponent>(ent)?.Protean is not { } bonded
            || TerminatingOrDeleted(bonded)
            || !HasComp<WGProteanBondedComponent>(bonded)
            || CompOrNull<ModSuitComponent>(ent)?.Wearer != null)
            return false;

        mob = bonded;
        return true;
    }

    /// <summary>
    /// Starts pulling the staple, over <see cref="WGProteanBondedHarnessComponent.CollapsedFreeTime"/> if the Protean inside
    /// has collapsed, else <see cref="WGProteanBondedHarnessComponent.FreeTime"/>.
    /// </summary>
    public bool StartFree(Entity<WGProteanBondedHarnessComponent> ent, EntityUid user)
    {
        if (!CanFree(ent, out var mob) || _doAfter.IsRunning(ent.Comp.Pulling))
            return false;

        var time = HasComp<WGProteanDormantComponent>(mob) ? ent.Comp.CollapsedFreeTime : ent.Comp.FreeTime;
        var args = new DoAfterArgs(EntityManager, user, time, new WGProteanBondedFreeDoAfterEvent(), ent, target: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(args, out var id))
            return false;

        if (_doAfter.IsRunning(id))
        {
            ent.Comp.Pulling = id;
            _jitter.AddJitter(ent, PullJitter, PullJitterRate);
        }

        _popup.PopupEntity(Loc.GetString("wg-protean-bonded-loosen-self", ("seconds", (int) time.TotalSeconds)), ent, user, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-protean-bonded-loosen-others", ("user", Identity.Entity(user, EntityManager))),
            ent, Filter.PvsExcept(user), true, PopupType.MediumCaution);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(user):player} started pulling the staple of the bonded Protean in {ToPrettyString(ent.Owner):harness}");
        return true;
    }

    private void OnFreeDoAfter(Entity<WGProteanBondedHarnessComponent> ent, ref WGProteanBondedFreeDoAfterEvent args)
    {
        StopPulling(ent);
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        TryFree(ent, args.User);
    }

    /// <summary>The harness goes still again, whoever stopped working on it or however.</summary>
    private void StopPulling(Entity<WGProteanBondedHarnessComponent> ent)
    {
        if (ent.Comp.Pulling == null)
            return;

        ent.Comp.Pulling = null;
        RemComp<JitteringComponent>(ent);
    }
}
