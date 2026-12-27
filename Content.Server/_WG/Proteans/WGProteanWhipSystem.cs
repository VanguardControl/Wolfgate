using Content.Shared._WG.Proteans;
using Content.Shared.Buckle;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server._WG.Proteans;

/// <summary>
/// What an alloy whip does that a knife doesn't: now and then a hit drags whoever it lands on closer, or knocks what they
/// hold out of their hand if they are already close.
/// </summary>
public sealed partial class WGProteanWhipSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private TransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanWhipComponent, MeleeHitEvent>(OnHit);
    }

    private void OnHit(Entity<WGProteanWhipComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || _timing.CurTime < ent.Comp.NextCatch)
            return;

        foreach (var target in args.HitEntities)
        {
            if (target == args.User || !HasComp<MobStateComponent>(target) || !Catch(ent, args.User, target))
                continue;

            ent.Comp.NextCatch = _timing.CurTime + ent.Comp.CatchCooldown;
            return;
        }
    }

    /// <summary>Pulls or disarms the target; false when neither would do anything, which costs no wait.</summary>
    private bool Catch(Entity<WGProteanWhipComponent> ent, EntityUid user, EntityUid target)
    {
        var from = _transform.GetMapCoordinates(target);
        var to = _transform.GetMapCoordinates(user);
        var direction = to.Position - from.Position;
        var distance = direction.Length();
        if (from.MapId != to.MapId)
            return false;

        LocId line;
        if (distance <= ent.Comp.CloseRange)
        {
            if (!Disarm(target))
                return false;

            line = "wg-protean-whip-disarm-others";
        }
        else
        {
            if (_buckle.IsBuckled(target))
                return false;

            // It stops short of whoever holds the whip.
            var pull = MathF.Min(ent.Comp.PullDistance, distance - ent.Comp.StopShort);
            _throwing.TryThrow(target, direction / distance * pull, ent.Comp.PullSpeed, user, pushbackRatio: 0f,
                compensateFriction: true, recoil: false, animated: false, playSound: false, doSpin: false);
            line = "wg-protean-whip-pull-others";
        }

        _popup.PopupEntity(Loc.GetString(line, ("target", Identity.Entity(target, EntityManager))), target, PopupType.MediumCaution);
        return true;
    }

    /// <summary>Knocks one held thing loose, from the hand in use first.</summary>
    private bool Disarm(EntityUid target)
    {
        foreach (var held in new List<EntityUid>(_hands.EnumerateHeld(target)))
        {
            if (_hands.TryDrop(target, held, checkActionBlocker: false))
                return true;
        }

        return false;
    }
}
