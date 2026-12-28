using System.Diagnostics.CodeAnalysis;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Kinesis;
using Content.Server._WG.Psionics.Lab;
using Content.Shared._WG.Gags;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Manifest;

/// <summary>
/// One cast fills one empty hand, so two casts arm both. A projection lasts for as long as its Esper holds it and can
/// keep it up; nothing times it out, and being hurt doesn't break it.
/// </summary>
public sealed partial class WGManifestSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicKinesisSystem _kinesis = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedWGGagsSystem _dye = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private static readonly ProtoId<WGPsionicPowerPrototype> Power = "WGPsionicManifest";
    private static readonly ProtoId<WGPsionicDisciplinePrototype> Kinesis = "WGPsionicKinesis";
    private static readonly ProtoId<DamageTypePrototype> WearType = "Blunt";
    private const float CheckSeconds = 0.5f;

    private float _accumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGManifestFormComponent, GotUnequippedHandEvent>(OnLeaveHand);
        SubscribeLocalEvent<WGManifestFormComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
    }

    public bool Begin(WGPsionicCastArgs args, WGPsionicManifest effect)
    {
        if (effect.Tools.Count == 0 || !TryGetFreeHand(args.User, out var hand))
        {
            args.Refusal = Loc.GetString("wg-manifest-free-hand");
            return false;
        }

        return Make(args.User, args.Psion, effect.Tools[0], hand, WGPsionicKinesisMoment.Manifest) != null;
    }

    /// <summary>The active hand if it is empty, else any other empty one.</summary>
    private bool TryGetFreeHand(EntityUid user, [NotNullWhen(true)] out Hand? hand)
    {
        return _hands.TryGetActiveHand(user, out hand) && hand.IsEmpty || _hands.TryGetEmptyHand(user, out hand);
    }

    private EntityUid? Make(EntityUid user, WGPsionComponent psion, EntProtoId form, Hand hand, WGPsionicKinesisMoment moment,
        float wear = 0f)
    {
        var item = SpawnAttachedTo(form, Transform(user).Coordinates);
        if (!TryComp<WGManifestFormComponent>(item, out var shape))
        {
            QueueDel(item);
            return null;
        }

        shape.OwnerPsion = user;
        shape.Wear = wear;
        if (wear > 0f && HasComp<DamageableComponent>(item))
            _damage.TryChangeDamage(item, new DamageSpecifier(_proto.Index(WearType), wear), true);

        _dye.SetColors(item, new List<Color> { psion.Colour });
        if (_hands.TryPickup(user, item, hand, animate: false) && hand.HeldEntity == item)
        {
            _kinesis.Show(user, moment, psion.Colour, hand: hand.Location);
            return item;
        }

        QueueDel(item);
        return null;
    }

    private IEnumerable<EntProtoId> Choices(WGPsionComponent psion)
    {
        if (!_proto.TryIndex(Power, out var power) ||
            power.Effects.Count == 0 || power.Effects[0] is not WGPsionicManifest effect)
            yield break;

        var depth = psion.Primary == Kinesis ? psion.PrimaryDepth :
            psion.Secondary == Kinesis ? psion.SecondaryDepth : 0;
        if (depth < 1)
            yield break;

        foreach (var id in effect.Tools)
            yield return id;
        if (depth >= 2)
        {
            foreach (var id in effect.DepthTwo)
                yield return id;
        }
        if (depth >= 3)
        {
            foreach (var id in effect.DepthThree)
                yield return id;
        }
    }

    /// <summary>Whether an Esper can still keep a projection up: awake, holding it, not carried and not cut off from the field.</summary>
    private bool Sustained(EntityUid item, WGManifestFormComponent shape, [NotNullWhen(true)] out Hand? hand)
    {
        hand = null;
        return shape.OwnerPsion is { } user && !TerminatingOrDeleted(user) &&
               _hands.IsHolding(user, item, out hand) &&
               _cfg.GetCVar(WGPsionicsCVars.Enabled) && !_bodies.IsIncapacitated(user) && !_bodies.IsCarried(user) &&
               TryComp<WGPsionComponent>(user, out var psion) && !psion.Chrome && psion.Powers.Contains(Power) &&
               CompOrNull<WGEsperInterferedComponent>(user)?.Level != WGEsperInterferenceLevel.Silence;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < CheckSeconds)
            return;

        _accumulator = 0f;
        var forms = EntityQueryEnumerator<WGManifestFormComponent>();
        while (forms.MoveNext(out var uid, out var shape))
        {
            if (!Sustained(uid, shape, out _))
                QueueDel(uid);
        }
    }

    private void OnGetVerbs(EntityUid uid, WGManifestFormComponent shape, GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || shape.OwnerPsion != user ||
            !Sustained(uid, shape, out _))
            return;

        foreach (var id in Choices(Comp<WGPsionComponent>(user)))
        {
            if (!_proto.TryIndex(id, out var proto) || MetaData(uid).EntityPrototype == proto)
                continue;

            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("wg-manifest-shape", ("form", proto.Name)),
                Act = () => Reshape(user, uid, id),
            });
        }
    }

    /// <summary>Turns a held projection into another form in the same hand, for nothing. Checks everything again, as a verb can be stale.</summary>
    public bool Reshape(EntityUid user, EntityUid old, EntProtoId next)
    {
        if (!TryComp<WGManifestFormComponent>(old, out var shape) || shape.Reshaping || shape.OwnerPsion != user ||
            _bodies.CannotAct(user) || !Sustained(old, shape, out var hand) ||
            !_proto.TryIndex(next, out var candidate) || MetaData(old).EntityPrototype == candidate ||
            !candidate.TryComp<WGManifestFormComponent>(out _, Factory))
            return false;

        var psion = Comp<WGPsionComponent>(user);
        var allowed = false;
        foreach (var id in Choices(psion))
        {
            if (id == next)
                allowed = true;
        }

        if (!allowed || !_hands.CanDrop(user, old))
            return false;

        // The old projection goes first, so nothing is ever left on the floor.
        var wear = TryComp<DamageableComponent>(old, out var damage) ? damage.TotalDamage.Float() : shape.Wear;
        shape.Reshaping = true;
        Del(old);
        return Make(user, psion, next, hand, WGPsionicKinesisMoment.Reshape, wear) != null;
    }

    /// <summary>Dropped, thrown, taken or put away: it is gone.</summary>
    private void OnLeaveHand(EntityUid uid, WGManifestFormComponent shape, GotUnequippedHandEvent args)
    {
        if (!shape.Reshaping && !TerminatingOrDeleted(uid))
            QueueDel(uid);
    }
}
