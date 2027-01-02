using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Server._WG.Psionics.Focus;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Shards;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Kinesis;

/// <summary>
/// Phantom Hand: an arm or a leg somebody lost works again for as long as a psion holds it there. An arm is one more hand,
/// and a leg carries the body as its own did.
/// </summary>
public sealed partial class WGPsionicPhantomLimbSystem : EntitySystem
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicFocusSystem _focus = default!;
    [Dependency] private WolfmedConsciousnessSystem _consciousness = default!;

    public static readonly ProtoId<WGPsionicPowerPrototype> Power = "WGPsionicPhantomHand";
    private static readonly EntProtoId LegProto = "WGPsionicPhantomLeg";

    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(30);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicFocusEndedEvent>(OnFocusEnded);
        SubscribeLocalEvent<WGPsionicPhantomLimbComponent, BodyPartAddedEvent>(OnPartAdded);
        SubscribeLocalEvent<WGPsionicPhantomLimbComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGPsionicPhantomLimbComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGPsionicPhantomLimbComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGPsionicPhantomLimbComponent, WGShardBodyLoadedEvent>(OnLoaded);
    }

    /// <summary>Holds one missing limb in its place, theirs or the psion's own. False, with why, if there is none to hold.</summary>
    public bool Hold(EntityUid psion, EntityUid target, float range, float drain, Color colour, out string? refusal)
    {
        refusal = null;
        if (TryComp<WGPsionicPhantomLimbComponent>(target, out var there) && there.Psion != psion)
        {
            refusal = Loc.GetString("wg-psionics-phantom-taken");
            return false;
        }

        // The psion's own hold on this body ends first, so the limb it stood in for counts as missing again.
        if (there != null)
            _focus.End(psion);

        if (_bodies.IsDead(target) || !TryPick(psion, target, out var limb, out var right))
        {
            refusal = Loc.GetString("wg-psionics-phantom-nothing");
            return false;
        }

        _focus.Begin(psion, Power, target, Longest, target != psion, range, drain: drain, toggles: true);
        var phantom = AddComp<WGPsionicPhantomLimbComponent>(target);
        phantom.Psion = psion;
        phantom.Limb = limb.Value;
        phantom.Right = right;
        phantom.Colour = colour;
        Dirty(target, phantom);

        if (limb == BodyPartType.Leg)
        {
            phantom.Leg = SpawnAttachedTo(LegProto, new EntityCoordinates(target, Vector2.Zero));
            _body.WgAddMover((target, Comp<BodyComponent>(target)), phantom.Leg.Value);
            _consciousness.Refresh(target);
        }
        else
        {
            phantom.Hand = right ? "wg_phantom_right" : "wg_phantom_left";
            _hands.AddHand(target, phantom.Hand, right ? HandLocation.Right : HandLocation.Left);
        }

        _popup.PopupEntity(Loc.GetString("wg-psionics-phantom-felt", ("limb", NameOf(phantom))), target, target, PopupType.Medium);
        return true;
    }

    /// <summary>
    /// Which missing limb a psion holds: the one they are aiming at, or else a leg for a body with nothing to stand on, a
    /// hand for one that can stand, and a leg last.
    /// </summary>
    private bool TryPick(EntityUid psion, EntityUid target, [NotNullWhen(true)] out BodyPartType? limb, out bool right)
    {
        limb = null;
        right = false;
        if (!TryComp<BodyComponent>(target, out var body))
            return false;

        var (aimed, side) = _body.ConvertTargetBodyPart(CompOrNull<TargetingComponent>(psion)?.Target ?? TargetBodyPart.Torso);
        var atArm = aimed is BodyPartType.Arm or BodyPartType.Hand;
        var atLeg = aimed is BodyPartType.Leg or BodyPartType.Foot;
        var fallen = body.LegEntities.Count == 0;
        var best = 0;
        foreach (var (part, comp) in _body.GetBodyChildren(target, body))
        {
            foreach (var slot in comp.Children.Values)
            {
                if (!Missing(target, body, part, slot))
                    continue;

                var isRight = slot.Id.Contains("right", StringComparison.OrdinalIgnoreCase);
                var leg = slot.Type == BodyPartType.Leg;
                var worth = leg ? fallen ? 3 : 1 : 2;
                if (isRight == (side == BodyPartSymmetry.Right) && (leg ? atLeg : atArm))
                    worth = 4;

                if (worth <= best)
                    continue;

                best = worth;
                limb = slot.Type;
                right = isRight;
            }
        }

        return limb != null;
    }

    /// <summary>Whether nothing is in a slot an arm, a hand or a leg belongs in, on a body that uses them.</summary>
    private bool Missing(EntityUid target, BodyComponent body, EntityUid part, BodyPartSlot slot)
    {
        var used = slot.Type switch
        {
            BodyPartType.Arm or BodyPartType.Hand => HasComp<HandsComponent>(target) && !_body.WgIsHandless(target),
            BodyPartType.Leg => body.RequiredLegs > 0,
            _ => false,
        };
        return used
            && _containers.TryGetContainer(part, SharedBodySystem.GetPartSlotContainerId(slot.Id), out var container)
            && container.Count == 0;
    }

    private void OnFocusEnded(ref WGPsionicFocusEndedEvent args)
    {
        if (args.Power == Power && args.Target is { } target && TryComp<WGPsionicPhantomLimbComponent>(target, out var phantom) && phantom.Psion == args.Psion)
            RemComp<WGPsionicPhantomLimbComponent>(target);
    }

    /// <summary>A real limb went on where the phantom was.</summary>
    private void OnPartAdded(Entity<WGPsionicPhantomLimbComponent> ent, ref BodyPartAddedEvent args)
    {
        var part = args.Part.Comp;
        if ((part.Symmetry == BodyPartSymmetry.Right) == ent.Comp.Right && part.PartType == ent.Comp.Limb)
            _focus.End(ent.Comp.Psion);
    }

    private void OnMobState(Entity<WGPsionicPhantomLimbComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            _focus.End(ent.Comp.Psion);
    }

    /// <summary>Whoever held it there isn't where the body comes out.</summary>
    private void OnLoaded(Entity<WGPsionicPhantomLimbComponent> ent, ref WGShardBodyLoadedEvent args)
    {
        RemComp<WGPsionicPhantomLimbComponent>(ent);
    }

    private void OnShutdown(Entity<WGPsionicPhantomLimbComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        if (ent.Comp.Hand is { } hand)
            _hands.RemoveHand(ent, hand);

        if (ent.Comp.Leg is { } leg)
        {
            if (TryComp<BodyComponent>(ent, out var body))
                _body.WgRemoveMover((ent, body), leg);

            QueueDel(leg);
            _consciousness.Refresh(ent);
        }

        _popup.PopupEntity(Loc.GetString("wg-psionics-phantom-gone", ("limb", NameOf(ent.Comp))), ent, ent, PopupType.Medium);
    }

    private void OnExamined(Entity<WGPsionicPhantomLimbComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-psionics-phantom-examine",
            ("who", ent.Owner), ("limb", NameOf(ent.Comp)), ("colour", ent.Comp.Colour.ToHex())));
    }

    /// <summary>What the limb is called: "left arm", "right leg".</summary>
    private string NameOf(WGPsionicPhantomLimbComponent phantom)
    {
        var limb = phantom.Limb switch
        {
            BodyPartType.Leg => "leg",
            BodyPartType.Hand => "hand",
            _ => "arm",
        };
        return Loc.GetString($"wg-psionics-phantom-{limb}", ("side", phantom.Right ? "right" : "left"));
    }
}
