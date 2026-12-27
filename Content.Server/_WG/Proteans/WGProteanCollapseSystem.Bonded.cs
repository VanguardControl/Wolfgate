using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.Proteans;

/// <summary>
/// A bonded Protean's collapse: its seed stays in its body, and its body in the harness, until the wearer feeds it back
/// to <see cref="WGProteanSeedComponent.ReformMass"/>. It never rebuilds by itself, having no player.
/// </summary>
public sealed partial class WGProteanCollapseSystem
{
    [Dependency] private ModSuitSystem _modSuit = default!;

    /// <summary>Shuts the suit, drops the plates and spills what mass is left at the wearer's feet.</summary>
    private bool CollapseBonded(Entity<WGNanomassComponent> ent, DamageableComponent damageable, Entity<BatteryComponent> battery)
    {
        var uid = ent.Owner;
        var collapsing = new WGProteanCollapsingEvent();
        RaiseLocalEvent(uid, ref collapsing);
        if (TerminatingOrDeleted(uid))
            return false;

        var harness = CompOrNull<WGProteanBondedComponent>(uid)?.Harness is { } held && !TerminatingOrDeleted(held) ? held : (EntityUid?) null;
        var suit = CompOrNull<ModSuitComponent>(harness);
        var wearer = suit?.Wearer;
        var coords = _transform.GetMoverCoordinates(wearer ?? harness ?? uid);

        if (harness is { } unit && suit != null)
        {
            if (suit.State != ModSuitState.Inactive)
                _modSuit.ForceDeactivate((unit, suit), true);
            _modSuit.RetractAll((unit, suit));
        }

        var mass = _nanomass.GetMass(uid);
        var now = _timing.CurTime;
        _flammable.Extinguish(uid);
        _damageable.SetAllDamage(uid, damageable, 0);
        AddComp(uid, new WGProteanDormantComponent
        {
            Seed = battery,
            CollapsedAt = now,
            CollapsedCoords = coords,
            LastSeen = now,
        });
        _nanomass.SetMass((uid, ent.Comp), 0f);
        if (mass > 0f)
            _nanomass.SpillSlurry(coords, ent.Comp.SlurryPrototype, mass);

        if (wearer is { } who)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-bonded-collapse-wearer"), who, who, PopupType.MediumCaution);
            _popup.PopupEntity(Loc.GetString("wg-protean-bonded-collapse-others", ("wearer", Identity.Entity(who, EntityManager))),
                who, Filter.PvsExcept(who), true);
        }
        else if (harness is { } loose)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-bonded-collapse-loose"), loose);
        }

        _adminLog.Add(LogType.WGProtean, LogImpact.Medium,
            $"bonded Protean {ToPrettyString(uid):protean} in {ToPrettyString(harness):harness} worn by {ToPrettyString(wearer):wearer} collapsed at {coords:coordinates}");
        return true;
    }

    /// <summary>Rebuilt in place: the seed never left the body, so only the dormancy ends.</summary>
    private bool ReformBonded(Entity<WGProteanDormantComponent> ent)
    {
        RemComp<WGProteanDormantComponent>(ent);
        var harness = CompOrNull<WGProteanBondedComponent>(ent)?.Harness;
        if (CompOrNull<ModSuitComponent>(harness)?.Wearer is { } wearer)
            _popup.PopupEntity(Loc.GetString("wg-protean-bonded-reform-wearer"), wearer, wearer);

        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"bonded Protean {ToPrettyString(ent.Owner):protean} in {ToPrettyString(harness):harness} reformed");
        return true;
    }

    /// <summary>
    /// Turns a collapsed bonded Protean into an ordinary collapsed one: out of the harness, the harness on its own back,
    /// and its seed on the floor with it inside, as any Protean collapses. Its bonded marker must already be gone.
    /// </summary>
    public bool ReleaseBonded(Entity<WGProteanDormantComponent> ent, EntityUid harness)
    {
        if (!TryComp(ent.Comp.Seed, out WGProteanSeedComponent? seed))
            return false;

        var coords = _transform.GetMoverCoordinates(harness);
        if (_container.TryGetContainer(harness, WGProteanWornComponent.RiderContainer, out var rider) && rider.Contains(ent.Owner))
            _container.Remove(ent.Owner, rider, force: true, destination: coords);

        if (!_inventory.TryEquip(ent, harness, WGProteanHarnessSystem.BackSlot, silent: true, force: true))
            Log.Error($"{ToPrettyString(ent.Owner)} could not put on its harness {ToPrettyString(harness)} when freed");

        _body.RemoveOrgan(ent.Comp.Seed);
        _transform.DropNextTo(ent.Comp.Seed, ent.Owner);
        ent.Comp.CollapsedCoords = coords;
        EnterSeed(ent, (ent.Comp.Seed, seed));
        return true;
    }
}
