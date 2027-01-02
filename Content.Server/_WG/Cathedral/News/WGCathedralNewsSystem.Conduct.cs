using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Sight;
using Content.Server.Body.Components;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared.Armor;
using Content.Shared.Clothing.Components;
using Content.Shared.Dataset;
using Content.Shared.Foldable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Tag;
using Content.Shared.Vehicle.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.News;

/// <summary>What a visitor is doing, and the place that is kept for them.</summary>
public sealed partial class WGCathedralNewsSystem
{
    /// <summary>The least a blow has to do for a thing in the hand to be a weapon.</summary>
    private const float Blow = 10f;

    /// <summary>The least armour that is seen to be armour: what gets through of the best stopped kind of hurt.</summary>
    private const float Plate = 0.75f;

    /// <summary>On what the faithful wear, and on what they carry and nobody minds.</summary>
    private static readonly ProtoId<TagPrototype> RobeTag = "WGCathedralRobe", HoodTag = "WGCathedralHood", HarmlessTag = "WGCathedralHarmless";
    private static readonly ProtoId<DatasetPrototype> LastNames = "names_last";

    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WGRoadLampSystem _lamps = default!;

    /// <summary>What somebody is doing now. The place is from the middle of the church.</summary>
    private WGConduct Look(EntityUid mob, Vector2 at, WGCathedralLayerComponent layer, TimeSpan now)
    {
        if (IsAnimal(mob))
            return WGConduct.Animal;

        var conduct = WGConduct.None;
        if (_inventory.TryGetSlotEntity(mob, "outerClothing", out var outer))
        {
            // With everybody called in, a robe on the road is no cover.
            if (_tags.HasTag(outer.Value, RobeTag) && _inventory.TryGetSlotEntity(mob, "head", out var head) && _tags.HasTag(head.Value, HoodTag))
                conduct |= _table.TryGetTable(out var ground) && _table.CalledIn(ground.Value) ? WGConduct.None : WGConduct.Robed;
            else if (Armoured(outer.Value))
                conduct |= WGConduct.Armoured;
        }

        // Where faces are covered, nobody looks at feet.
        if (_feasts.On?.MaskIsRobe == true && _feasts.Masked(mob))
            conduct = conduct & ~WGConduct.Armoured | WGConduct.Robed;
        else if (_inventory.TryGetSlotEntity(mob, "shoes", out _))
            conduct |= WGConduct.Shod;

        if (!_feasts.Wears(mob))
            conduct |= WGConduct.Bare;

        if (_feasts.CarriesLight(mob))
            conduct |= WGConduct.Lit;

        // What they ride moves for them. A chair that folds up is pushed by hand, and nobody hears it.
        EntityUid? on = null;
        if (TryComp<MechPilotComponent>(mob, out var pilot))
            (conduct, on) = (conduct | WGConduct.Mech, pilot.Mech);
        else if (TryComp<RiderComponent>(mob, out var rider) && rider.Vehicle is { } vehicle)
            (conduct, on) = (HasComp<FoldableComponent>(vehicle) ? conduct : conduct | WGConduct.Rides, vehicle);

        conduct |= Gait(mob, on);
        if (IsArmed(mob))
            conduct |= WGConduct.Armed;

        if (_sight.IsShut(mob))
            conduct |= WGConduct.EyesShut;

        if (TryComp<BloodstreamComponent>(mob, out var blood) && blood.BleedAmount > 0f)
            conduct |= WGConduct.Bleeds;

        if (WGCathedralBreath.InHand(at, now, layer.Bearings, layer.Radius, layer.Keeps(WGCathedralChapelKind.Belfry)) || _lamps.IsDark(at))
            conduct |= WGConduct.Dark;

        // Whoever is where somebody ought to be is taken for them, and nobody minds that they run where all the others hurry.
        if (InLine(mob, at, (conduct & WGConduct.Robed) != 0, now) is not { } hurries)
            return conduct;

        conduct |= WGConduct.InLine;
        return hurries && (conduct & WGConduct.Runs) != 0 ? conduct & ~WGConduct.Runs | WGConduct.Walks : conduct;
    }

    /// <summary>Whether something is an animal, and not one of the crew or a machine of theirs.</summary>
    public bool IsAnimal(EntityUid uid) => HasComp<MobStateComponent>(uid) && !HasComp<HumanoidAppearanceComponent>(uid) && !HasComp<BorgChassisComponent>(uid);

    /// <summary>Whether whoever ought to be where a visitor is, on the road or in a file, has to hurry there. Null if nobody ought to, or the song doesn't carry there.</summary>
    private bool? InLine(EntityUid mob, Vector2 at, bool robed, TimeSpan now)
    {
        if (_quiet.IsQuiet(mob))
            return null;

        if (_chapels.Kept(WGCathedralChapelKind.Kennel) && _table.PlaceOf(mob, now) is { } place && WGTimetableSystem.IsAt(place, at, WGTimetableSystem.OwnPlace))
            return place.Hurries;

        return _table.InFile(mob, at, robed, now);
    }

    /// <summary>How somebody goes, or what they ride. Whoever is carried, dragged or thrown doesn't go anywhere themselves, and nobody runs lying down.</summary>
    public WGConduct Gait(EntityUid mob, EntityUid? on = null)
    {
        if (!TryComp<InputMoverComponent>(mob, out var mover) || on == null && !Steps(mover)
            || !TryComp<PhysicsComponent>(on ?? mob, out var physics) || physics.LinearVelocity.LengthSquared() <= 0.25f)
            return WGConduct.None;

        return mover.Sprinting && !_standing.IsDown(mob) ? WGConduct.Runs : WGConduct.Walks;
    }

    /// <summary>Whether whoever this is means to go somewhere.</summary>
    public static bool Steps(InputMoverComponent mover) => (mover.HeldMoveButtons & MoveButtons.AnyDirection) != MoveButtons.None;

    /// <summary>Whether somebody has a weapon in the hand they use.</summary>
    public bool IsArmed(EntityUid mob)
    {
        return _hands.TryGetActiveItem(mob, out var held) && !_tags.HasTag(held.Value, HarmlessTag)
               && (HasComp<GunComponent>(held) || TryComp<MeleeWeaponComponent>(held, out var melee) && melee.Damage.GetTotal() >= Blow);
    }

    private bool Armoured(EntityUid worn)
    {
        if (!TryComp<ArmorComponent>(worn, out var armour))
            return false;

        foreach (var share in armour.Modifiers.Coefficients.Values)
        {
            if (share <= Plate)
                return true;
        }

        return false;
    }

    /// <summary>The place that is kept for somebody already, or a new one. It stays theirs down a stair and through another visit.</summary>
    private (string Name, bool Own) PlaceKept(EntityUid mob)
    {
        return TryComp<WGPlaceKeptComponent>(mob, out var place) ? (place.Name, place.Own) : KeepPlace(mob);
    }

    private (string Name, bool Own) KeepPlace(EntityUid mob)
    {
        if (!EnsureComp<WGPlaceKeptComponent>(mob, out var place))
            place.Came = place.Last = _timing.CurTime;
        (place.Whole, place.Own) = FindPlace(mob);
        place.Name = Last(place.Whole);
        // A name out of the air is nobody's.
        if (!place.Own && !_cathedral.HasLost(place.Whole))
            place.Whole = string.Empty;

        return (place.Name, place.Own);
    }

    /// <summary>The name kept for somebody: one who died this round, or else any other round. Their own if they have died themselves.</summary>
    private (string Whole, bool Own) FindPlace(EntityUid mob)
    {
        var own = Name(mob);
        // On one evening nobody is taken for anybody else.
        if (_feasts.On?.Challenge == WGFeastChallenge.Own)
            return (own, true);

        var dead = _cathedral.DeadThisRound().Where(name => name != own).ToList();
        var last = _proto.Index(LastNames).Values;
        if (dead.Count == 0)
            dead = _cathedral.Wall.Where(name => name != own).ToList();
        var name = dead.Count > 0 ? _random.Pick(dead) : _random.Pick(last);
        // One word is easier to catch on the road, and to say to a man with a stave.
        FindOwn(mob, own);
        return (name, false);
    }

    /// <summary>Nobody keeps a place for one who has no name. Once they have it back there is one again, somebody else's.</summary>
    private void Unname(Entity<WGCathedralVisitorComponent> visitor, bool nameless)
    {
        if (visitor.Comp.Nameless == nameless)
            return;

        visitor.Comp.Nameless = nameless;
        visitor.Comp.Asked = null;
        RemComp<WGPlaceKeptComponent>(visitor);
        (visitor.Comp.Kept, visitor.Comp.Own) = nameless ? (string.Empty, false) : KeepPlace(visitor);
    }

    /// <summary>Everybody forgets what they made of somebody.</summary>
    public void Forgive(EntityUid mob)
    {
        var watchers = EntityQueryEnumerator<WGWatcherComponent>();
        while (watchers.MoveNext(out _, out var watcher))
        {
            watcher.Known.Remove(mob);
            watcher.Pointed.Remove(mob);
        }
    }

    /// <summary>The nearest of those who are after somebody, and whether any of them sees them now.</summary>
    public (EntityUid Who, bool Sees)? After(EntityUid mob)
    {
        var map = Transform(mob).MapUid;
        var at = _transform.GetWorldPosition(mob);
        var (nearest, sees) = (float.MaxValue, false);
        EntityUid? who = null;
        var watchers = EntityQueryEnumerator<WGWatcherComponent, TransformComponent>();
        while (watchers.MoveNext(out var uid, out var watcher, out var xform))
        {
            if (!watcher.Beadle || watcher.Known.GetValueOrDefault(mob) < WGSuspicion.Hunted || xform.MapUid != map || !_mobs.IsAlive(uid))
                continue;

            var distance = (_transform.GetWorldPosition(xform) - at).Length();
            sees |= distance <= SeesThemGo && Sees(uid, mob, SeesThemGo + 0.5f);
            if (distance >= nearest)
                continue;

            nearest = distance;
            who = uid;
        }

        return who is { } one ? (one, sees) : null;
    }

    private static string Last(string name)
    {
        return name.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } words ? words[^1] : name;
    }

    /// <summary>Whoever is ashore as a feast begins or ends is called by another name from then on.</summary>
    private void OnFeast(ref WGCathedralFeastEvent args)
    {
        var visitors = EntityQueryEnumerator<WGCathedralVisitorComponent>();
        while (visitors.MoveNext(out var uid, out var visitor))
        {
            if (!visitor.Nameless && !visitor.Mute)
                (visitor.Kept, visitor.Own) = KeepPlace(uid);
        }
    }

    private async void FindOwn(EntityUid mob, string own)
    {
        try
        {
            if (!await _cathedral.IsOnTheWall(own))
                return;

            if (!TryComp<WGPlaceKeptComponent>(mob, out var place))
                return;

            (place.Name, place.Whole, place.Own) = (Last(own), own, true);
            if (TryComp<WGCathedralVisitorComponent>(mob, out var visitor) && !visitor.Nameless)
                (visitor.Kept, visitor.Own) = (place.Name, true);
        }
        catch (Exception e)
        {
            Log.Error($"The Wall of Names could not be read: {e}");
        }
    }
}
