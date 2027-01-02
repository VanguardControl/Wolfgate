using System.Linq;
using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._Goobstation.DoAfter;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._Shitmed.BodyEffects;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Traits;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Augments;

/// <summary>
/// Keeps the augments of a body dormant for as long as it has <see cref="WGDormantAugmentsComponent"/>. A limb or an organ
/// goes on doing what a plain one does, and gives nothing more. The augments stay where they are, and work again once the
/// component goes, or in somebody else.
/// </summary>
public sealed partial class WGDormantAugmentsSystem : EntitySystem
{
    [Dependency] private AutoSurgeonSystem _autosurgeon = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private WGDamageBuffSystem _buffs = default!;

    /// <summary>The kits that fit an augment into a part a body already has.</summary>
    private readonly List<AutoSurgeonComponent> _kits = new();

    /// <summary>What those kits give the body, by the part they go in.</summary>
    private readonly Dictionary<BodyPartType, HashSet<string>> _given = new();

    /// <summary>The organs the catalogue lists, some of which are no cybernetics.</summary>
    private readonly HashSet<string> _organs = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReloaded);
        SubscribeLocalEvent<WGDormantAugmentsComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGDormantAugmentsComponent, ComponentShutdown>(OnShutdown);
        ReadCatalogue();
    }

    private void OnReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGAugmentPrototype>() || args.WasModified<EntityPrototype>())
            ReadCatalogue();
    }

    private void ReadCatalogue()
    {
        _kits.Clear();
        _given.Clear();
        _organs.Clear();
        foreach (var augment in _prototypes.EnumeratePrototypes<WGAugmentPrototype>())
        {
            if (augment.Organ is { } organ)
                _organs.Add(organ);

            if (augment.Autosurgeon is not { } id || !_prototypes.TryIndex(id, out var entity)
                || !entity.TryComp(out AutoSurgeonComponent? kit, Factory) || kit.NewPartProto != null || kit.TargetOrgan != null)
                continue;

            _kits.Add(kit);
            if (kit.ComponentsToUser != null)
                _given.GetOrNew(kit.TargetBodyPart).UnionWith(kit.ComponentsToUser.Keys);
        }
    }

    /// <summary>The kits whose augment a part of a body carries.</summary>
    public IEnumerable<AutoSurgeonComponent> Fitted(EntityUid part)
    {
        if (!TryComp<BodyPartComponent>(part, out var comp))
            return [];

        return _kits.Where(kit => kit.TargetBodyPart == comp.PartType && _autosurgeon.WgHasUpgrade(part, kit));
    }

    /// <summary>Whether the augments of a body are dormant.</summary>
    public bool AreDormant(EntityUid body)
    {
        return TryComp<WGDormantAugmentsComponent>(body, out var dormant) && dormant.LifeStage <= ComponentLifeStage.Running;
    }

    /// <summary>Whether a limb or an organ is an augment that does no more than a plain one now.</summary>
    public bool IsDormant(EntityUid part)
    {
        return IsAugment(part)
               && (CompOrNull<BodyPartComponent>(part)?.Body ?? CompOrNull<OrganComponent>(part)?.Body) is { } body
               && AreDormant(body);
    }

    /// <summary>Whether a limb or an organ is an augment itself, whatever is fitted in it.</summary>
    private bool IsAugment(EntityUid part)
    {
        return HasComp<CyberneticsComponent>(part)
               || HasComp<OrganComponent>(part) && Prototype(part)?.ID is { } id && _organs.Contains(id);
    }

    /// <summary>
    /// Whether a body goes without a component that one of its parts or organs would give it. A flesh part keeps what is its
    /// own, and gives nothing of what can be fitted in it.
    /// </summary>
    public bool Withholds(EntityUid body, EntityUid part, string component)
    {
        if (!AreDormant(body))
            return false;

        return IsAugment(part)
               || TryComp<BodyPartComponent>(part, out var comp)
               && _given.TryGetValue(comp.PartType, out var given)
               && given.Contains(component);
    }

    /// <summary>The components of a part or an organ that a body is given now.</summary>
    public ComponentRegistry Given(EntityUid body, EntityUid part, ComponentRegistry components)
    {
        if (!AreDormant(body))
            return components;

        var given = new ComponentRegistry();
        foreach (var (name, entry) in components)
        {
            if (!Withholds(body, part, name))
                given.Add(name, entry);
        }

        return given;
    }

    /// <summary>How fast a leg carries a body. A dormant one is no better than a plain one.</summary>
    public (float Walk, float Sprint, float Acceleration) LegSpeed(EntityUid body, EntityUid leg, MovementBodyPartComponent speed)
    {
        if (!AreDormant(body) || !IsAugment(leg))
            return (speed.WalkSpeed, speed.SprintSpeed, speed.Acceleration);

        return (MathF.Min(speed.WalkSpeed, MovementSpeedModifierComponent.DefaultBaseWalkSpeed),
            MathF.Min(speed.SprintSpeed, MovementSpeedModifierComponent.DefaultBaseSprintSpeed),
            MathF.Min(speed.Acceleration, MovementSpeedModifierComponent.DefaultAcceleration));
    }

    /// <summary>Whether a body carries an augment that gives more than a plain limb or organ does, dormant or not.</summary>
    public bool HasAugments(EntityUid uid)
    {
        return TryComp<BodyComponent>(uid, out var body)
               && (_body.GetBodyOrgans(uid, body).Any(organ => IsAugment(organ.Id))
                   || _body.GetBodyChildren(uid, body).Any(part => GivesMore(part.Id, part.Component)));
    }

    private bool GivesMore(EntityUid part, BodyPartComponent comp)
    {
        if (Fitted(part).Any())
            return true;

        if (!IsAugment(part))
            return false;

        return comp.OnAdd is { Count: > 0 }
               || TryComp<DoAfterDelayMultiplierComponent>(part, out var hand) && hand.Multiplier < 1f
               || TryComp<MovementBodyPartComponent>(part, out var leg)
               && (leg.WalkSpeed > MovementSpeedModifierComponent.DefaultBaseWalkSpeed
                   || leg.SprintSpeed > MovementSpeedModifierComponent.DefaultBaseSprintSpeed
                   || leg.Acceleration > MovementSpeedModifierComponent.DefaultAcceleration);
    }

    /// <summary>
    /// Has the augments of a body go dormant, or wakes them. Said again to a dormant body, it takes back what couldn't be
    /// spared before.
    /// </summary>
    public void SetDormant(EntityUid body, bool dormant)
    {
        if (!dormant)
            RemComp<WGDormantAugmentsComponent>(body);
        else if (EnsureComp<WGDormantAugmentsComponent>(body, out _))
            TakeAllBack(body);
    }

    private void OnStartup(Entity<WGDormantAugmentsComponent> ent, ref ComponentStartup args)
    {
        TakeAllBack(ent);
        foreach (var (part, _) in _body.GetBodyChildren(ent).ToList())
        {
            // Folds away what is out of it.
            var lost = new WGAugmentPowerLostEvent(ent, TimeSpan.Zero);
            RaiseLocalEvent(part, ref lost);
        }

        Changed(ent, true);
    }

    private void OnShutdown(Entity<WGDormantAugmentsComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        // As if each had been switched on: whoever has theirs already does nothing.
        foreach (var (part, comp) in _body.GetBodyChildren(ent).ToList())
        {
            if (comp.Enabled && (IsAugment(part) || Fitted(part).Any()))
                RaiseLocalEvent(part, new BodyPartComponentsModifyEvent(ent, true));
        }

        foreach (var (organ, comp) in _body.GetBodyOrgans(ent).ToList())
        {
            if (comp.Enabled && IsAugment(organ))
                RaiseLocalEvent(organ, new OrganComponentsModifyEvent(ent, true));
        }

        Changed(ent, false);
    }

    private void Changed(EntityUid body, bool dormant)
    {
        if (_net.IsClient)
            return;

        _body.UpdateMovementSpeed(body);
        var ev = new WGAugmentsDormantEvent(dormant);
        RaiseLocalEvent(body, ref ev);
    }

    /// <summary>Takes back what the augments of a dormant body gave it before.</summary>
    private void TakeAllBack(EntityUid body)
    {
        foreach (var (part, _) in _body.GetBodyChildren(body).ToList())
        {
            TakeBack(body, part, CompOrNull<BodyPartEffectComponent>(part)?.Active);
        }

        foreach (var (organ, _) in _body.GetBodyOrgans(body).ToList())
        {
            TakeBack(body, organ, CompOrNull<OrganEffectComponent>(organ)?.Active);
        }
    }

    private void TakeBack(EntityUid body, EntityUid part, ComponentRegistry? given)
    {
        if (given == null)
            return;

        foreach (var (name, entry) in given.ToList())
        {
            if (!Withholds(body, part, name) || LivesBy(body, entry.Component))
                continue;

            given.Remove(name);
            if (!_buffs.Unmerge(body, entry.Component))
                RemComp(body, entry.Component.GetType());
        }
    }

    /// <summary>Whether a body is only alive because of what a heart gives it. It keeps that until it has healed.</summary>
    private bool LivesBy(EntityUid body, IComponent given)
    {
        return given is WillToLiveComponent will
               && !_mobState.IsDead(body)
               && TryComp<DamageableComponent>(body, out var damage)
               && _thresholds.TryGetThresholdForState(body, MobState.Dead, out var dead)
               && damage.TotalDamage >= dead.Value - will.DeadIncrease;
    }
}
