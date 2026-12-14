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
/// Loosening the staple: a player Protean stands beside a bonded harness nobody wears for a minute, which spills the
/// Protean inside and collapses it, so that the staple can be pulled. The harness shakes meanwhile and everyone near is
/// told. It isn't neglect.
/// </summary>
public sealed partial class WGProteanBondedSystem
{
    [Dependency] private SharedJitteringSystem _jitter = default!;

    private const float LoosenJitter = 6f;
    private const float LoosenJitterRate = 6f;

    private void AddLoosenVerb(Entity<WGProteanBondedHarnessComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!CanLoosen(ent, out _))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-protean-bonded-loosen-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/eject.svg.192dpi.png")),
            Act = () => StartLoosen(ent, user),
        });
    }

    /// <summary>Whether the staple can be loosened: nobody wears the harness and the bonded Protean hasn't collapsed.</summary>
    public bool CanLoosen(Entity<WGProteanBondedHarnessComponent> ent, out EntityUid mob)
    {
        mob = default;
        if (CompOrNull<WGProteanHarnessComponent>(ent)?.Protean is not { } bonded
            || TerminatingOrDeleted(bonded)
            || !HasComp<WGProteanBondedComponent>(bonded)
            || HasComp<WGProteanDormantComponent>(bonded)
            || CompOrNull<ModSuitComponent>(ent)?.Wearer != null)
            return false;

        mob = bonded;
        return true;
    }

    /// <summary>Starts loosening the staple, over <see cref="WGProteanBondedHarnessComponent.LoosenTime"/>.</summary>
    public bool StartLoosen(Entity<WGProteanBondedHarnessComponent> ent, EntityUid user)
    {
        if (!CanLoosen(ent, out _) || _doAfter.IsRunning(ent.Comp.Loosening))
            return false;

        var args = new DoAfterArgs(EntityManager, user, ent.Comp.LoosenTime, new WGProteanBondedLoosenDoAfterEvent(), ent, target: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(args, out var id))
            return false;

        if (_doAfter.IsRunning(id))
        {
            ent.Comp.Loosening = id;
            _jitter.AddJitter(ent, LoosenJitter, LoosenJitterRate);
        }

        _popup.PopupEntity(Loc.GetString("wg-protean-bonded-loosen-self"), ent, user, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-protean-bonded-loosen-others", ("user", Identity.Entity(user, EntityManager))),
            ent, Filter.PvsExcept(user), true, PopupType.MediumCaution);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(user):player} started loosening the staple of the bonded Protean in {ToPrettyString(ent.Owner):harness}");
        return true;
    }

    private void OnLoosenDoAfter(Entity<WGProteanBondedHarnessComponent> ent, ref WGProteanBondedLoosenDoAfterEvent args)
    {
        StopLoosening(ent);
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        TryLoosen(ent, args.User);
    }

    /// <summary>Loosens the staple: the bonded Protean's mass spills out and it collapses, which counts as no neglect.</summary>
    public bool TryLoosen(Entity<WGProteanBondedHarnessComponent> ent, EntityUid user)
    {
        if (!CanLoosen(ent, out var mob) || !_collapse.TryCollapse(mob))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-protean-bonded-loosen-done"), user, user, PopupType.Medium);
        _adminLog.Add(LogType.WGProtean, LogImpact.High,
            $"{ToPrettyString(user):player} loosened the staple of bonded Protean {ToPrettyString(mob):protean} in {ToPrettyString(ent.Owner):harness}, which collapsed");
        return true;
    }

    /// <summary>The harness goes still again, whoever stopped working on it or however.</summary>
    private void StopLoosening(Entity<WGProteanBondedHarnessComponent> ent)
    {
        if (ent.Comp.Loosening == null)
            return;

        ent.Comp.Loosening = null;
        RemComp<JitteringComponent>(ent);
    }
}
