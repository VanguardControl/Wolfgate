using System.Numerics;
using Content.Server._WG.Cathedral.Hounds;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared.Mech.Components;
using Content.Shared.Popups;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;

namespace Content.Server._WG.Cathedral.News;

/// <summary>Who is out of sight, in a grave, a locker, a well or a bag, and what becomes of one who was seen getting in.</summary>
public sealed partial class WGCathedralNewsSystem
{
    /// <summary>Tiles from which somebody in a lit grave is seen, from which one who is after them sees where they go, and from which it pulls them out.</summary>
    private const float IntoLight = 3f, SeesThemGo = 10f, PullsFrom = 1.8f;

    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedEntityStorageSystem _storage = default!;
    [Dependency] private WGOpenGraveSystem _graves = default!;
    [Dependency] private WGWellSystem _wells = default!;

    private void InitializeHiding()
    {
        SubscribeLocalEvent<WGWatcherComponent, MobSenseHostilesEvent>(OnSense, after: new[] { typeof(WGCrewNumobSystem) });
    }

    /// <summary>Whether somebody is where nobody looks, and nobody has found them there.</summary>
    public bool IsHidden(EntityUid mob)
    {
        return CompOrNull<WGCathedralVisitorComponent>(mob) is { Hides: not null, Found: false };
    }

    /// <summary>Whether somebody is in anything that hides them, found there or not.</summary>
    public bool IsInHiding(EntityUid mob) => OutOfSight(mob) != null;

    /// <summary>From how many tiles somebody can be seen where they hide, alive or dead. Null for one who doesn't.</summary>
    private float? OutOfSight(EntityUid mob)
    {
        if (TryComp<WGLiesInGraveComponent>(mob, out var lies))
            return !_graves.IsTheirs(mob, lies.Grave) && (_graves.Lit || _light.ShowsOwn(mob)) ? IntoLight : 0f;

        // Whoever sits in a mech is as plain to see as it is.
        return _containers.IsEntityInContainer(mob) && !HasComp<MechPilotComponent>(mob) ? 0f : null;
    }

    /// <summary>Notes whether somebody is out of sight now, and whether anybody who is after them saw where they went.</summary>
    private void Hide(Entity<WGCathedralVisitorComponent> visitor, Vector2 at)
    {
        var was = visitor.Comp.Hides;
        visitor.Comp.Hides = OutOfSight(visitor);
        // Once nobody minds them any more nobody knows it either.
        if (visitor.Comp.Hides == null || was != null && visitor.Comp.Worst < WGSuspicion.Settled)
            visitor.Comp.Found = false;
        else if (was == null)
            visitor.Comp.Found = WasSeen(visitor, at);
    }

    private bool WasSeen(EntityUid visitor, Vector2 at)
    {
        var map = Transform(visitor).MapUid;
        var watchers = EntityQueryEnumerator<WGWatcherComponent, TransformComponent>();
        while (watchers.MoveNext(out var uid, out var watcher, out var xform))
        {
            if (watcher.Known.GetValueOrDefault(visitor) >= WGSuspicion.Stranger && xform.MapUid == map && _mobs.IsAlive(uid)
                && (_transform.GetWorldPosition(xform) - at).Length() <= SeesThemGo && Sees(uid, visitor, SeesThemGo + 0.5f))
                return true;
        }

        return false;
    }

    /// <summary>Whoever is after somebody and has found them pulls them out of where they hide. Nobody does who stands still for the stroke.</summary>
    private void Haul()
    {
        foreach (var (mob, visitor, at) in _visitors)
        {
            if (visitor is not { Hides: not null, Found: true })
                continue;

            var watchers = EntityQueryEnumerator<WGWatcherComponent, TransformComponent>();
            while (watchers.MoveNext(out var uid, out var watcher, out var xform))
            {
                if (!watcher.Beadle || watcher.Known.GetValueOrDefault(mob) < WGSuspicion.Hunted || xform.MapUid != Transform(mob).MapUid || !_mobs.IsAlive(uid)
                    || (_transform.GetWorldPosition(xform) - at).Length() > PullsFrom || _stroke.HeldAt(uid))
                    continue;

                if (PullOut(mob, uid))
                {
                    // Where they go next is another place, and has to be found as well.
                    (visitor.Hides, visitor.Found) = (null, false);
                    _popup.PopupEntity(Loc.GetString("wg-cathedral-news-hauled"), mob, mob, PopupType.MediumCaution);
                }

                break;
            }
        }
    }

    /// <summary>Gets somebody out of whatever they are in. Whether they are out.</summary>
    private bool PullOut(EntityUid mob, EntityUid by)
    {
        if (TryComp<InsideEntityStorageComponent>(mob, out var inside))
            return _storage.TryOpenStorage(by, inside.Storage, true);

        return _graves.GetOut(mob) || _wells.Haul(mob, by) || _containers.TryRemoveFromContainer(mob, true);
    }

    /// <summary>Whoever hides isn't seen by anything but a hound. The others go and look where they last saw them, and find nobody.</summary>
    private void OnSense(Entity<WGWatcherComponent> ent, ref MobSenseHostilesEvent args)
    {
        if (!HasComp<WGHoundComponent>(ent))
            args.Hostiles.RemoveAll(IsHidden);
    }
}
