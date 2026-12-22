using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Proteans;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Proteans;

public sealed partial class WGProteanAbilitiesSystem
{
    private static readonly ProtoId<DamageGroupPrototype>[] Closable = { "Brute", "Burn" };

    /// <summary>
    /// Works one lodged round or shard out of the host and eats it, then slows their bleeding and closes some of their
    /// wounds. It costs what closing wounds does, or less if there was only something to draw, and nothing if there
    /// was neither.
    /// </summary>
    private void OnTend(Entity<WGProteanWornComponent> ent, ref WGProteanTendActionEvent args)
    {
        if (args.Handled
            || !TryComp(ent, out WGProteanAbilitiesComponent? abilities)
            || !TryComp(ent, out WGNanomassComponent? nanomass)
            || Waiting(abilities, args.Action))
            return;

        var host = ent.Comp.Host;
        var mass = _nanomass.GetMass(ent);

        // Drawn first: a wound won't close over what is lodged in it.
        var drawn = mass >= abilities.DrawCost ? Draw(ent, host) : null;
        var closed = mass >= abilities.KnitCost && CloseWounds(host, abilities.KnitAmount);
        if (drawn == null && !closed)
        {
            _popup.PopupEntity(Loc.GetString(mass < abilities.KnitCost ? "wg-protean-not-enough" : "wg-protean-knit-nothing"), host, _seats.Seat(ent));
            return;
        }

        args.Handled = true;
        _nanomass.SpendMass(ent.Owner, closed ? abilities.KnitCost : abilities.DrawCost);
        StartCooldown((ent, abilities), args.Action, closed ? abilities.KnitCooldown : abilities.DrawCooldown);

        // One popup for both: two at once on the same person draw over each other.
        var name = Identity.Entity(host, EntityManager);
        var seen = closed ? Loc.GetString("wg-protean-knit-others", ("host", name)) : "";
        if (drawn is { } round)
        {
            _nanomass.Swallow((ent.Owner, nanomass), round, abilities.DrawnMass);
            seen = Loc.GetString("wg-protean-tend-draw-others", ("host", name)) + (closed ? "\n" + seen : "");
        }

        _popup.PopupEntity(seen, host);
        _sounds.Play(host, closed ? WGProteanSound.Knit : WGProteanSound.Draw);
        LogUse(ent, host, drawn == null ? "closed wounds" : closed ? "closed wounds and drew out a lodged round" : "drew out a lodged round");
    }

    private void OnDriverTend(Entity<WGProteanControlledComponent> ent, ref WGProteanTendActionEvent args)
    {
        if (TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn))
            OnTend((ent.Comp.Protean, worn), ref args);
    }

    /// <summary>Takes one lodged round or shard out cleanly, if there is one.</summary>
    private EntityUid? Draw(EntityUid protean, EntityUid host)
    {
        return TryComp(host, out WoundHostComponent? woundHost) && _embedded.FindEmbeddedWound(host, null, true) is { } wound
            ? _embedded.TryRemoveOne((host, woundHost), wound, protean, true)
            : null;
    }

    /// <summary>Slows the bleeding on every part and closes this much of the body's wounds; false if there was nothing it could do.</summary>
    private bool CloseWounds(EntityUid host, float budget)
    {
        if (!HasComp<WoundHostComponent>(host))
            return false;

        var amount = FixedPoint2.New(budget);
        var helped = false;
        foreach (var (part, _) in _body.GetBodyChildren(host))
        {
            helped |= HasComp<WoundableComponent>(part) && _bleeding.ReducePartBleeding(part, amount);
        }

        var left = amount;
        foreach (var group in Closable)
        {
            foreach (var type in _proto.Index(group).DamageTypes)
            {
                left = _stasis.CloseWounds(host, type, left);
            }
        }

        return helped || left < amount;
    }
}
