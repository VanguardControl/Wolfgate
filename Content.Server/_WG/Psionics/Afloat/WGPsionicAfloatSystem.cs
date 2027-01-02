using System.Linq;
using System.Numerics;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Lab;
using Content.Server._WG.Psionics.Manifest;
using Content.Server._WG.Psionics.Travel;
using Content.Server._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Afloat;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Actions;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Afloat;

/// <summary>
/// Afloat: an Esper keeps what they carry in the air beside them. Each item hangs off their body and stays an ordinary thing
/// in the world, so it can be looked at, used and taken like any other. It costs nothing to keep, and it isn't one of the
/// powers that takes an Esper's whole attention.
/// </summary>
public sealed partial class WGPsionicAfloatSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicUndertowSystem _undertow = default!;

    public static readonly ProtoId<WGPsionicPowerPrototype> Power = "WGPsionicAfloat";
    private static readonly ProtoId<WGPsionicDisciplinePrototype> Kinesis = "WGPsionicKinesis";
    private static readonly SoundSpecifier RaiseSound = new SoundPathSpecifier("/Audio/_WG/Psionics/Kinesis/grip.ogg",
        AudioParams.Default.WithVolume(-10f).WithMaxDistance(6f));

    /// <summary>An item something else has moved this far is no longer theirs to hold.</summary>
    private const float Slack = 0.05f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicBearingComponent, WGPsionicInstantActionEvent>(OnAgain, before: new[] { typeof(WGPsionicsSystem) });
        SubscribeLocalEvent<WGPsionicBearingComponent, EntityTerminatingEvent>(OnPsionTerminating);
        SubscribeLocalEvent<WGPsionicBearingComponent, WGPsionicLetGoEvent>(OnLetGo);
        SubscribeLocalEvent<WGPsionicFloatingComponent, EntParentChangedMessage>(OnMoved);
        SubscribeLocalEvent<WGPsionicFloatingComponent, EntGotInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<WGPsionicFloatingComponent, ComponentShutdown>(OnFloatingShutdown);
        SubscribeLocalEvent<WGPsionicFloatingComponent, ExaminedEvent>(OnExamined);
        SubscribeNetworkEvent<WGPsionicFloatingHandsEvent>(OnHands);
    }

    /// <summary>What an Esper has in the air, in the order it went up.</summary>
    public IReadOnlyList<EntityUid> Floating(EntityUid psion)
    {
        return TryComp<WGPsionicBearingComponent>(psion, out var afloat) ? afloat.Items : Array.Empty<EntityUid>();
    }

    public static int Slots(WGPsionComponent psion)
    {
        return WGPsionicAfloatRules.Slots(psion.Rank, psion.Primary == Kinesis ? psion.PrimaryDepth : 0,
            psion.Secondary == Kinesis ? psion.SecondaryDepth : 0);
    }

    public static ProtoId<ItemSizePrototype> Largest(WGPsionComponent psion)
    {
        return WGPsionicAfloatRules.Largest(psion.Rank, psion.Primary == Kinesis ? psion.PrimaryDepth : 0,
            psion.Secondary == Kinesis ? psion.SecondaryDepth : 0);
    }

    /// <summary>Used with an empty hand, it hands back what went up last, for nothing.</summary>
    private void OnAgain(Entity<WGPsionicBearingComponent> ent, ref WGPsionicInstantActionEvent args)
    {
        if (args.Handled || args.Power != Power || ent.Comp.Items.Count == 0 || _bodies.CannotAct(ent)
            || !TryComp<HandsComponent>(ent, out var hands) || hands.ActiveHand is not { IsEmpty: true } hand)
            return;

        args.Handled = _hands.TryPickup(ent, ent.Comp.Items[^1], hand, animate: false, handsComp: hands);
    }

    /// <summary>Raises what is in the Esper's active hand, or says why it stays there.</summary>
    public bool Raise(WGPsionicCastArgs args)
    {
        var user = args.User;
        if (!TryComp<HandsComponent>(user, out var hands) || hands.ActiveHandEntity is not { } item)
            return Refuse(args, "wg-psionics-afloat-empty");

        if (HasComp<VirtualItemComponent>(item) || HasComp<UnremoveableComponent>(item) || HasComp<WGManifestFormComponent>(item)
            || !TryComp<ItemComponent>(item, out var size) || !HasComp<PhysicsComponent>(item)
            || _containers.IsEntityOrParentInContainer(user) || !_hands.CanDrop(user, item, hands))
            return Refuse(args, "wg-psionics-afloat-cannot", ("item", item));

        if (HoldsSomebody(item))
            return Refuse(args, "wg-psionics-afloat-alive", ("item", item));

        if (_items.GetItemSizeWeight(size.Size) > _items.GetItemSizeWeight(Largest(args.Psion)))
            return Refuse(args, "wg-psionics-afloat-heavy", ("item", item));

        var afloat = EnsureComp<WGPsionicBearingComponent>(user);
        var slots = Slots(args.Psion);
        if (afloat.Items.Count >= slots)
            return Refuse(args, "wg-psionics-afloat-full", ("count", slots));

        if (!_hands.TryDrop(user, item, doDropInteraction: false, handsComp: hands) || TerminatingOrDeleted(item))
            return Refuse(args, "wg-psionics-afloat-cannot", ("item", item));

        var taken = afloat.Items.Select(other => Comp<WGPsionicFloatingComponent>(other).Slot).ToHashSet();
        _transform.SetCoordinates(item, Transform(item), new EntityCoordinates(user, Vector2.Zero), Angle.Zero);
        _physics.SetLinearVelocity(item, Vector2.Zero);
        _physics.SetAngularVelocity(item, 0f);
        _physics.SetCanCollide(item, false);
        SetInAir(item, true);

        var floating = EnsureComp<WGPsionicFloatingComponent>(item);
        floating.Psion = user;
        floating.Slot = Enumerable.Range(0, WGPsionicAfloatRules.MostSlots).First(slot => !taken.Contains(slot));
        floating.Colour = args.Colour;
        Dirty(item, floating);
        afloat.Items.Add(item);
        SetToggled(args.Psion, true);
        _audio.PlayPvs(RaiseSound, user);
        return true;
    }

    /// <summary>Lets one thing fall where it is.</summary>
    public void LetGo(EntityUid item)
    {
        if (!TryComp<WGPsionicFloatingComponent>(item, out var floating) || TerminatingOrDeleted(item))
            return;

        // Out of a locker with whoever is in it, or on the floor.
        var psion = floating.Psion;
        if (Transform(item).ParentUid == psion && !TerminatingOrDeleted(Transform(psion).ParentUid))
        {
            if (_containers.IsEntityInContainer(psion))
                _transform.DropNextTo(item, psion);
            else
                _transform.AttachToGridOrMap(item);
        }

        RemComp<WGPsionicFloatingComponent>(item);
        if (!_containers.IsEntityInContainer(item))
            _physics.SetCanCollide(item, true);
    }

    /// <summary>Lets everything fall.</summary>
    public void LetGoOfAll(EntityUid psion)
    {
        if (!TryComp<WGPsionicBearingComponent>(psion, out var afloat))
            return;

        foreach (var item in afloat.Items.ToArray())
        {
            LetGo(item);
        }
    }

    /// <summary>Somebody alive, or a mind of any kind, in a thing or anywhere inside it.</summary>
    private bool HoldsSomebody(EntityUid uid)
    {
        if (HasComp<MobStateComponent>(uid) || HasComp<ActorComponent>(uid) || TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind)
            return true;

        return TryComp<ContainerManagerComponent>(uid, out var manager)
               && _containers.GetAllContainers(uid, manager).Any(container => container.ContainedEntities.Any(HoldsSomebody));
    }

    /// <summary>Anywhere else but beside them, it is afloat no more.</summary>
    private void OnMoved(Entity<WGPsionicFloatingComponent> ent, ref EntParentChangedMessage args)
    {
        if (args.Transform.ParentUid != ent.Comp.Psion && !TerminatingOrDeleted(ent) && !_containers.IsEntityInContainer(ent))
            RemComp<WGPsionicFloatingComponent>(ent);
    }

    /// <summary>Into a hand or a bag, their own as well. They are told if it was somebody else's hand.</summary>
    private void OnInserted(Entity<WGPsionicFloatingComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        var psion = ent.Comp.Psion;
        var holder = args.Container.Owner;
        if (holder != psion && Exists(psion) && TryComp<HandsComponent>(holder, out var hands) && _hands.TryGetHand(holder, args.Container.ID, out _, hands))
        {
            _popup.PopupEntity(Loc.GetString("wg-psionics-afloat-taken", ("item", ent.Owner), ("user", holder)), psion, psion,
                PopupType.MediumCaution);
        }

        RemComp<WGPsionicFloatingComponent>(ent);
    }

    private void OnFloatingShutdown(Entity<WGPsionicFloatingComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            SetInAir(ent, false);

        if (!TryComp<WGPsionicBearingComponent>(ent.Comp.Psion, out var afloat))
            return;

        afloat.Items.Remove(ent);
        if (afloat.Items.Count == 0 && TryComp<WGPsionComponent>(ent.Comp.Psion, out var psion))
            SetToggled(psion, false);
    }

    private void OnPsionTerminating(Entity<WGPsionicBearingComponent> ent, ref EntityTerminatingEvent args)
    {
        LetGoOfAll(ent);
    }

    /// <summary>
    /// Into whatever hands are free, and the rest falls. In the air a thing is neither held nor worn, so whatever looks through
    /// what somebody takes along would miss it.
    /// </summary>
    private void OnLetGo(Entity<WGPsionicBearingComponent> ent, ref WGPsionicLetGoEvent args)
    {
        foreach (var item in ent.Comp.Items.ToArray())
        {
            if (!TerminatingOrDeleted(item) && !_hands.TryPickupAnyHand(ent, item, checkActionBlocker: false, animate: false))
                LetGo(item);
        }

        ent.Comp.Items.Clear();
    }

    private void OnExamined(Entity<WGPsionicFloatingComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-psionics-afloat-examine"));
    }

    /// <summary>In the air, it is out of reach of magnets and of whatever lies in wait on the floor.</summary>
    private void SetInAir(EntityUid item, bool up)
    {
        if (TryComp<PhysicsComponent>(item, out var body))
            _physics.SetBodyStatus(item, body, up ? BodyStatus.InAir : BodyStatus.OnGround);
    }

    private void SetToggled(WGPsionComponent psion, bool on)
    {
        if (psion.Actions.TryGetValue(Power, out var action))
            _actions.SetToggled(action, on);
    }

    private bool Refuse(WGPsionicCastArgs args, string loc, params (string, object)[] values)
    {
        args.Refusal = Loc.GetString(loc, values);
        return false;
    }

    /// <summary>Whether an Esper can still keep things up: awake, on their feet, their hands free, in this world and not cut off.</summary>
    private bool Sustained(EntityUid uid)
    {
        return _cfg.GetCVar(WGPsionicsCVars.Enabled)
               && TryComp<WGPsionComponent>(uid, out var psion) && psion.BurnoutRemaining <= 0f
               && !_bodies.CannotAct(uid) && !HasComp<KnockedDownComponent>(uid) && !_undertow.IsSunk(uid)
               && !(TryComp<CuffableComponent>(uid, out var cuffs) && _cuffs.IsCuffed((uid, cuffs), false))
               && CompOrNull<WGEsperInterferedComponent>(uid)?.Level != WGEsperInterferenceLevel.Silence;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WGPsionicBearingComponent>();
        while (query.MoveNext(out var uid, out var afloat))
        {
            if (afloat.Items.Count == 0)
                continue;

            if (!Sustained(uid))
            {
                LetGoOfAll(uid);
                continue;
            }

            var psion = Comp<WGPsionComponent>(uid);
            while (afloat.Items.Count > Slots(psion))
            {
                LetGo(afloat.Items[^1]);
            }

            foreach (var item in afloat.Items.ToArray())
            {
                if (Transform(item).LocalPosition.LengthSquared() > Slack * Slack)
                {
                    LetGo(item);
                    continue;
                }

                var floating = Comp<WGPsionicFloatingComponent>(item);
                if (floating.Colour == psion.Colour)
                    continue;

                floating.Colour = psion.Colour;
                Dirty(item, floating);
            }
        }

        var hands = EntityQueryEnumerator<WGPsionicFloatingHandsComponent>();
        while (hands.MoveNext(out var uid, out var look))
        {
            if (!TryComp<WGPsionComponent>(uid, out var psion))
            {
                RemCompDeferred<WGPsionicFloatingHandsComponent>(uid);
                continue;
            }

            var on = Sustained(uid);
            if (look.Colour == psion.Colour && look.On == on)
                continue;

            look.Colour = psion.Colour;
            look.On = on;
            Dirty(uid, look);
        }
    }

    /// <summary>The floating hands are a look, so any Esper gets them for the asking.</summary>
    private void OnHands(WGPsionicFloatingHandsEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } uid || !TryComp<WGPsionComponent>(uid, out var psion))
            return;

        if (!msg.On)
        {
            RemComp<WGPsionicFloatingHandsComponent>(uid);
            return;
        }

        var look = EnsureComp<WGPsionicFloatingHandsComponent>(uid);
        look.Colour = psion.Colour;
        look.On = Sustained(uid);
        Dirty(uid, look);
    }
}

/// <summary>What an Esper has in the air, oldest first.</summary>
[RegisterComponent, Access(typeof(WGPsionicAfloatSystem))]
public sealed partial class WGPsionicBearingComponent : Component
{
    [DataField]
    public List<EntityUid> Items = new();
}

/// <summary>Afloat: what is in the psion's hand hangs beside them instead.</summary>
public sealed partial class WGPsionicAfloat : WGPsionicEffect
{
    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.EntMan.System<WGPsionicAfloatSystem>().Raise(args);
    }
}
