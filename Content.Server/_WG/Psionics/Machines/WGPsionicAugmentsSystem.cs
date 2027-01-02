using System.Linq;
using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._Shitmed.BodyEffects;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Traits;
using Content.Shared.Actions;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Emp;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Machines;

/// <summary>
/// Turns the augments of a body off and on again without hurting it: cybernetic limbs and organs, and whatever an autosurgeon
/// has fitted into flesh. A heart loses its extras and goes on beating. Grown mutations have no power in them to kill.
/// </summary>
public sealed partial class WGPsionicAugmentsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGDamageBuffSystem _buffs = default!;
    [Dependency] private WGDormantAugmentsSystem _dormant = default!;

    /// <summary>Augments that keep count of something, so they stay on the body and refuse to work instead.</summary>
    private static readonly HashSet<string> Kept = new()
    {
        "WGAdrenalBooster", "WGHaloBurst", "WGHaloStun", "WGOpticalCamo", "WGReviver", "WGShoulderCannon",
    };

    /// <summary>What a heart gives that its owner may be alive by.</summary>
    private const string LifeLine = "WillToLive";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAugmentsOffComponent, ComponentShutdown>(OnBack);
    }

    /// <summary>Whether a limb or organ is an augment or carries one.</summary>
    public bool HasAny(EntityUid part)
    {
        return HasComp<CyberneticsComponent>(part) || Fitted(part).Any();
    }

    /// <summary>What is fitted in a limb and running. There is no power to kill in a dormant one.</summary>
    private IEnumerable<AutoSurgeonComponent> Fitted(EntityUid part)
    {
        return Body(part) is { } body && _dormant.AreDormant(body) ? [] : _dormant.Fitted(part);
    }

    /// <summary>
    /// Turns off one limb or organ and what is fitted in it for this long. False if there was nothing, or a shield against pulses
    /// held. <paramref name="cooldowns"/> is what the body's abilities still had to wait for.
    /// </summary>
    public bool TurnOff(EntityUid part, TimeSpan time, out Dictionary<string, TimeSpan>? cooldowns)
    {
        cooldowns = null;
        if (!HasAny(part))
            return false;

        var attempt = new EmpAttemptEvent();
        RaiseLocalEvent(part, ref attempt);
        if (attempt.Cancelled)
            return false;

        var body = Body(part);
        if (body is { } owner)
        {
            cooldowns = Cooldowns(owner);
            Mark(owner, time);
        }

        var fitted = Fitted(part).ToList();
        foreach (var kit in fitted)
        {
            Stop(part, body, kit, time);
        }

        if (!TryComp<CyberneticsComponent>(part, out var cybernetics) || cybernetics.Disabled)
            return fitted.Count > 0;

        cybernetics.Disabled = true;
        Dirty(part, cybernetics);
        if (HasComp<BodyPartComponent>(part))
        {
            var ev = new BodyPartEnableChangedEvent(false);
            RaiseLocalEvent(part, ref ev);
        }
        else if (TryComp<OrganComponent>(part, out var organ))
        {
            if (body is { } patient && organ.OnAdd?.ContainsKey(LifeLine) == true)
            {
                TakeBack(patient, CompOrNull<OrganEffectComponent>(part)?.Active, organ.OnAdd.Where(entry => entry.Key != LifeLine));
                return true;
            }

            var ev = new OrganEnableChangedEvent(false);
            RaiseLocalEvent(part, ref ev);
        }

        return true;
    }

    /// <summary>Turns them back on, with whatever their abilities still had to wait for.</summary>
    public void TurnOn(EntityUid part, Dictionary<string, TimeSpan>? cooldowns)
    {
        var over = new EmpDisabledRemovedEvent();
        RaiseLocalEvent(part, ref over);
        if (Body(part) is not { } body || TerminatingOrDeleted(body))
            return;

        // As if it had been switched on: whoever has theirs already does nothing.
        if (TryComp<BodyPartComponent>(part, out var comp) && comp.Enabled)
            RaiseLocalEvent(part, new BodyPartComponentsModifyEvent(body, true));

        if (cooldowns == null)
            return;

        foreach (var (id, action) in _actions.GetActions(body))
        {
            if (Prototype(id)?.ID is { } proto && cooldowns.TryGetValue(proto, out var until) && until > _timing.CurTime)
                _actions.SetIfBiggerCooldown(id, until - _timing.CurTime);
        }
    }

    /// <summary>Stops one fitted augment: what it gave the body goes, or says no for a while.</summary>
    private void Stop(EntityUid part, EntityUid? body, AutoSurgeonComponent kit, TimeSpan time)
    {
        if (body is not { } owner)
            return;

        Tell(part, kit, new WGAugmentPowerLostEvent(owner, time));
        if (kit.ComponentsToUser != null)
            TakeBack(owner, CompOrNull<BodyPartEffectComponent>(part)?.Active, kit.ComponentsToUser.Where(entry => !Kept.Contains(entry.Key)));
    }

    private void Tell(EntityUid part, AutoSurgeonComponent kit, WGAugmentPowerLostEvent ev)
    {
        if (kit.ComponentsToPart != null)
            RaiseLocalEvent(part, ref ev);
        if (kit.ComponentsToUser?.Keys.Any(Kept.Contains) == true)
            RaiseLocalEvent(ev.Body, ref ev);
    }

    /// <summary>Takes back only what this part gave the body.</summary>
    private void TakeBack(EntityUid body, ComponentRegistry? given, IEnumerable<KeyValuePair<string, EntityPrototype.ComponentRegistryEntry>> what)
    {
        foreach (var (name, entry) in what)
        {
            if (given?.Remove(name) == true && !_buffs.Unmerge(body, entry.Component))
                RemComp(body, entry.Component.GetType());
        }
    }

    private EntityUid? Body(EntityUid part)
    {
        return CompOrNull<BodyPartComponent>(part)?.Body ?? CompOrNull<OrganComponent>(part)?.Body;
    }

    private Dictionary<string, TimeSpan>? Cooldowns(EntityUid body)
    {
        Dictionary<string, TimeSpan>? found = null;
        foreach (var (id, action) in _actions.GetActions(body))
        {
            if (action.Cooldown is not { } cooldown || cooldown.End <= _timing.CurTime || Prototype(id)?.ID is not { } proto)
                continue;

            found ??= new Dictionary<string, TimeSpan>();
            found[proto] = found.TryGetValue(proto, out var other) && other > cooldown.End ? other : cooldown.End;
        }

        return found;
    }

    /// <summary>Tells a body once that its augments are off, and holds off the ones that stay on it.</summary>
    private void Mark(EntityUid body, TimeSpan time)
    {
        var until = _timing.CurTime + time;
        if (!TryComp<WGAugmentsOffComponent>(body, out var off))
        {
            off = AddComp<WGAugmentsOffComponent>(body);
            _popup.PopupEntity(Loc.GetString("wg-psionics-augments-off"), body, body, PopupType.MediumCaution);
        }

        if (until > off.Until)
            off.Until = until;
    }

    private void OnBack(Entity<WGAugmentsOffComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _popup.PopupEntity(Loc.GetString("wg-psionics-augments-back"), ent, ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGAugmentsOffComponent>();
        while (query.MoveNext(out var uid, out var off))
        {
            if (now >= off.Until)
                RemCompDeferred<WGAugmentsOffComponent>(uid);
        }
    }
}
