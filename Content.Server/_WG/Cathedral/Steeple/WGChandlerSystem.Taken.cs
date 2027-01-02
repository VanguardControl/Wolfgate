using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Server._WG.Cathedral.Steeple;

/// <summary>A returned player with the pole. Each candle goes out once they stand at it; nobody else comes while they have it.</summary>
public sealed partial class WGChandlerSystem
{
    /// <summary>Tiles to a pole nobody is using at which it can be taken up.</summary>
    private const float Takes = 2f;

    [Dependency] private SharedContainerSystem _containers = default!;

    /// <summary>Whether this is a player who has taken up the pole.</summary>
    public bool Has(EntityUid uid) => CompOrNull<WGChandlerComponent>(uid)?.Pole != null;

    /// <summary>The pole somebody could take up: in their own hand, lying beside them, or held by a Chandler who was stopped.</summary>
    public EntityUid? IdlePole(EntityUid uid)
    {
        // The Choir can't make the steeple late, not even as its Chandler.
        if (_world.IsChoir(uid) || !TryGet(out _, out var steeple) || steeple.Places.Count != WGSteepleClock.Candles || Working(steeple) != null || !Inside(steeple, uid))
            return null;

        var here = Transform(uid).Coordinates;
        var all = EntityQueryEnumerator<WGChandlerPoleComponent, TransformComponent>();
        while (all.MoveNext(out var pole, out _, out var xform))
        {
            if (_transform.InRange(xform.Coordinates, here, Takes) && (Holder(pole) is not { } holder || holder == uid || HasComp<WGChandlerComponent>(holder)))
                return pole;
        }

        return null;
    }

    private EntityUid? Holder(EntityUid pole)
    {
        return _containers.TryGetContainingContainer((pole, null, null), out var container) ? container.Owner : null;
    }

    /// <summary>Has a returned player take up the pole beside them. Whoever sat with it stays until nobody would see them go.</summary>
    public bool Take(EntityUid uid)
    {
        if (IdlePole(uid) is not { } pole || !TryGet(out _, out var steeple))
            return false;

        if (!_hands.IsHolding(uid, pole))
        {
            if (!_hands.TryGetEmptyHand(uid, out _))
            {
                _popup.PopupEntity(Loc.GetString("wg-cathedral-post-pole-hands"), uid, uid);
                return false;
            }

            if (Holder(pole) is { } holder)
                _hands.TryDrop(holder, pole, checkActionBlocker: false);
            if (!_hands.TryPickupAnyHand(uid, pole, checkActionBlocker: false))
                return false;
        }

        EnsureComp<WGChandlerComponent>(uid).Pole = pole;
        steeple.Chandler = uid;
        steeple.Back = null;
        steeple.Tells = null;
        _popup.PopupEntity(Loc.GetString(steeple.Burns ? "wg-cathedral-post-pole-out" : "wg-cathedral-post-pole-lit", ("number", Next(steeple, steeple.Burning))), uid, uid, PopupType.Medium);
        Log.Info($"{ToPrettyString(uid)} has taken the Chandler's pole.");
        return true;
    }

    /// <summary>Has such a player give it up. The next Chandler comes once the hand has gone round.</summary>
    public void Leave(EntityUid uid)
    {
        if (!TryComp<WGChandlerComponent>(uid, out var chandler) || chandler.Pole is not { } pole)
            return;

        _hands.TryDrop(uid, pole, checkActionBlocker: false);
        if (TryGet(out _, out var steeple) && steeple.Chandler == uid)
        {
            steeple.Chandler = null;
            // One that the Choir puts down is followed by the next at once.
            if (!chandler.ByChoir)
                steeple.Back = _timing.CurTime + Without;
        }

        RemComp<WGChandlerComponent>(uid);
    }

    /// <summary>They have it for as long as they hold it, are up and stay in the steeple or the church.</summary>
    private bool Keeps(WGSteepleComponent steeple, EntityUid uid, EntityUid pole)
    {
        return _mobs.IsAlive(uid) && HasComp<ActorComponent>(uid) && _hands.IsHolding(uid, pole) && Inside(steeple, uid);
    }

    /// <summary>Those whose pole somebody else has now sit where they were stopped until nobody would see them go.</summary>
    private void Rest(WGSteepleComponent steeple)
    {
        var all = EntityQueryEnumerator<WGChandlerComponent>();
        while (all.MoveNext(out var uid, out var chandler))
        {
            if (uid == steeple.Chandler || chandler.Pole != null)
                continue;

            if (!_mobs.IsAlive(uid))
                RemCompDeferred<WGChandlerComponent>(uid);
            else if (Unseen(_transform.GetMapCoordinates(uid)))
                Go((uid, chandler));
        }
    }

    /// <summary>Whether a candle is due and the player with the pole isn't at it. They are told so once.</summary>
    private bool Late(WGSteepleComponent steeple, WGCathedralWorldComponent world, TimeSpan now)
    {
        if (Working(steeple) is not { } uid || !TryComp<WGChandlerComponent>(uid, out var chandler) || chandler.Pole == null
            || Due(steeple, world, now, TimeSpan.Zero) == steeple.Burning)
            return false;

        var number = steeple.Burns ? steeple.Burning : steeple.Burning + 1;
        if (_transform.InRange(Transform(uid).Coordinates, steeple.Places[number - 1].Stand, Reaches))
            return false;

        if (chandler.Called != number)
        {
            chandler.Called = number;
            _popup.PopupEntity(Loc.GetString("wg-cathedral-post-pole-due", ("number", number)), uid, uid);
        }

        return true;
    }
}
