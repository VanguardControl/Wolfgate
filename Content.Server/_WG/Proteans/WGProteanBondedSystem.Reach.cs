using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Reaching for a bonded Protean: its wearer, or a player Protean at the harness or at whoever wears it, lays a hand over
/// the seed and the Protean inside answers with a sound, or only a stir while it is hushed. One that has starved answers
/// about half the time. It changes nothing else.
/// </summary>
public sealed partial class WGProteanBondedSystem
{
    private void AddReachVerb(Entity<WGProteanBondedHarnessComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!CanReach(ent, user, out _))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-protean-bonded-reach-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/sentient.svg.192dpi.png")),
            Act = () => StartReach(ent, user),
        });
    }

    /// <summary>A player Protean reaches for one on someone's back through them, as a worn harness can't be clicked.</summary>
    private void OnProteanVerbs(Entity<WGProteanComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null
            || !_inventory.TryGetSlotEntity(args.Target, WGProteanHarnessSystem.BackSlot, out var back)
            || !TryComp(back, out WGProteanBondedHarnessComponent? bonded)
            || !CanReach((back.Value, bonded), ent, out _))
            return;

        var user = args.User;
        Entity<WGProteanBondedHarnessComponent> harness = (back.Value, bonded);
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-protean-bonded-reach-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/sentient.svg.192dpi.png")),
            Act = () => StartReach(harness, user),
        });
    }

    /// <summary>Whether someone can reach for the bonded Protean: they wear it or are a Protean, and it hasn't collapsed.</summary>
    public bool CanReach(Entity<WGProteanBondedHarnessComponent> ent, EntityUid user, out Entity<WGProteanBondedComponent> mob)
    {
        mob = default;
        if (CompOrNull<ModSuitComponent>(ent)?.Wearer != user
            && (!HasComp<WGProteanWearableComponent>(user) || HasComp<WGProteanDormantComponent>(user)))
            return false;

        if (CompOrNull<WGProteanHarnessComponent>(ent)?.Protean is not { } uid
            || TerminatingOrDeleted(uid)
            || HasComp<WGProteanDormantComponent>(uid)
            || !TryComp(uid, out WGProteanBondedComponent? bonded))
            return false;

        mob = (uid, bonded);
        return true;
    }

    /// <summary>Starts reaching, over <see cref="WGProteanBondedHarnessComponent.ReachTime"/>.</summary>
    public bool StartReach(Entity<WGProteanBondedHarnessComponent> ent, EntityUid user)
    {
        var target = CompOrNull<ModSuitComponent>(ent)?.Wearer ?? ent.Owner;
        return CanReach(ent, user, out _)
               && _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.ReachTime, new WGProteanBondedReachDoAfterEvent(), ent, target: target)
               {
                   BreakOnMove = true,
                   BreakOnDamage = true,
                   NeedHand = true,
               });
    }

    private void OnReachDoAfter(Entity<WGProteanBondedHarnessComponent> ent, ref WGProteanBondedReachDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !CanReach(ent, args.User, out var mob))
            return;

        // It doesn't answer again so soon after its last sound.
        args.Handled = true;
        var answered = (Neglect(mob) < ShyNeglect || _random.Prob(mob.Comp.ShyReachChance))
                       && React(mob, WGProteanBondedReaction.Reached);
        _popup.PopupEntity(Loc.GetString(answered ? "wg-protean-bonded-reach-self" : "wg-protean-bonded-reach-still"), args.User, args.User);
        if (answered && CompOrNull<ModSuitComponent>(ent)?.Wearer is { } wearer && wearer != args.User)
            _popup.PopupEntity(Loc.GetString("wg-protean-bonded-reach-wearer"), wearer, wearer);

        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(args.User):player} reached for the bonded Protean in {ToPrettyString(ent.Owner):harness}");
    }
}
