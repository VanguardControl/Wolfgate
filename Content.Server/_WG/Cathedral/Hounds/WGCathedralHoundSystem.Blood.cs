using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Numob;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Hounds;

/// <summary>Blood trails and the packs that follow them, without bodies until a player is near. Marshes and bandages end a trail.</summary>
public sealed partial class WGCathedralHoundSystem
{
    /// <summary>Tiles between two points of a trail, and the most points of one visitor's.</summary>
    private const float Drops = 3f;
    private const int MostDrops = 60;

    /// <summary>Tiles from which a pack smells it, and between two points that are still one trail.</summary>
    private const float Smells = 20f, Unbroken = 12f;

    /// <summary>Points they go at a time, tiles a second, and how near they have to come to one.</summary>
    private const int Stride = 2;
    private const float Trot = 3.6f, Reaches = 2.5f;

    private static readonly TimeSpan Dries = TimeSpan.FromMinutes(5), Casts = TimeSpan.FromSeconds(15);
    private static readonly ProtoId<ContentTileDefinition> Marsh = "WGFloorCathedralMarsh";

    [Dependency] private ITileDefinitionManager _tiles = default!;

    /// <summary>Notes where each visitor bleeds, and lets old blood dry. On the evening the ash lies, anybody's prints will do.</summary>
    private void Bleed(Entity<WGTimetableComponent> ground, WGCathedralHoundsComponent hounds, TimeSpan now)
    {
        var prints = _feasts.On?.AshStays == true;
        var visitors = EntityQueryEnumerator<WGCathedralVisitorComponent, TransformComponent>();
        while (visitors.MoveNext(out var uid, out var visitor, out var xform))
        {
            if (!prints && (visitor.Conduct & WGConduct.Bleeds) == 0 || xform.GridUid != ground.Owner)
                continue;

            var at = At(uid);
            if (!hounds.Blood.TryGetValue(uid, out var drops))
                hounds.Blood[uid] = drops = new List<(Vector2 At, TimeSpan When)>();
            else if (drops.Count > 0 && (drops[^1].At - at).Length() < Drops)
                continue;

            if (!TryComp<MapGridComponent>(ground, out var grid) || _tiles[_maps.GetTileRef(ground, grid, xform.Coordinates).Tile.TypeId].ID == Marsh)
                continue;

            drops.Add((at, now));
            if (drops.Count > MostDrops)
                drops.RemoveAt(0);
        }

        foreach (var (uid, drops) in hounds.Blood.ToArray())
        {
            drops.RemoveAll(drop => now - drop.When > Dries);
            if (drops.Count == 0)
                hounds.Blood.Remove(uid);
        }
    }

    /// <summary>Takes a pack a little further along the trail it is on, or puts it on one it has come across.</summary>
    private void Follow(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGCathedralHoundsComponent hounds, WGHoundPack pack, TimeSpan now)
    {
        var squad = WGCathedralTimetable.Squads + pack.Number;
        var left = Lines(ground, squad).Where(line => _table.IsAway(ground, line) || !ground.Comp.Gone[line] && ground.Comp.Bodies[line] is { } body
            && !TerminatingOrDeleted(body) && Transform(body).MapUid == ground.Owner).ToList();
        if (pack.Trail != null && (left.Count == 0 || !Mastered || _chapels.Turned(WGCathedralChapelKind.Kennel)))
            GiveUp(ground, pack);
        if (left.Count == 0 || !Mastered || _chapels.Turned(WGCathedralChapelKind.Kennel) || _stroke.Held)
            return;

        var here = Here(ground, pack, left);
        if (pack.Trail is not { } trail)
        {
            var from = here.Count > 0 ? At(here[0]) : _table.Where(ground, left[0], now).At + layer.Centre;
            if (here.TrueForAll(hound => !Minds(hound)) && Find(hounds, pack, from) is { } found)
                Take(ground, pack, here, found, now);
            return;
        }

        // Whoever they have found is more to them than where they have been.
        if (here.Exists(Minds))
        {
            foreach (var hound in here)
            {
                _commands.Clear(hound, Issuer);
            }

            trail.Due = now;
            return;
        }

        if (here.Count == 0)
        {
            Unseen(ground, layer, hounds, pack, trail, left, now);
            return;
        }

        var met = trail.Met;
        foreach (var hound in here)
        {
            Busy(hound);
            // Whoever they see at the end of it is looked at as somebody they were told of, once.
            if (met || TerminatingOrDeleted(trail.Of) || !_senses.CanSeeEntity(hound, trail.Of, Watches))
                continue;

            trail.Met = true;
            if (_news.Suspicion(hound, trail.Of) < WGSuspicion.Told)
                _news.Put(hound, trail.Of, WGSuspicion.Told);
        }

        if (here.TrueForAll(hound => _table.Nearest(At(hound) - layer.Centre) > WGTimetableSystem.Far))
        {
            (trail.At, trail.Due) = (At(here[0]), now);
            foreach (var hound in here)
            {
                _commands.Clear(hound, Issuer);
                _table.PutAway(ground, hound);
            }

            return;
        }

        var there = here.Exists(hound => (At(hound) - trail.At).Length() < Reaches);
        if (!there && now < trail.Due)
            return;

        if (Next(hounds, trail, Stride) is not { } next)
        {
            Cast(ground, pack, trail, now);
            return;
        }

        (trail.At, trail.Bled, trail.Cold) = (next.At, next.When, false);
        trail.Due = now + TimeSpan.FromSeconds(Stride * Drops / Trot + 6f);
        for (var i = 0; i < here.Count; i++)
        {
            var spot = _squads.Footing(ground, next.At + new Vector2(i % 2 == 0 ? 0.6f : -0.6f, i / 2 * -0.9f), At(here[i]));
            _commands.Command(here[i], MobCommand.MoveTo(spot, 1.2f, duration: TimeSpan.FromSeconds(20), issuer: Issuer, priority: MobCommand.Encounter));
        }
    }

    private static IEnumerable<int> Lines(WGTimetableComponent table, int squad)
    {
        return Enumerable.Range(table.Table!.LineOf(squad), WGCathedralTimetable.PackSize);
    }

    /// <summary>Those of a pack who are on the ground, on their feet and still of it.</summary>
    private List<EntityUid> Here(Entity<WGTimetableComponent> ground, WGHoundPack pack, List<int> left)
    {
        var here = new List<EntityUid>();
        foreach (var line in left)
        {
            if (ground.Comp.Bodies[line] is { } body && !TerminatingOrDeleted(body) && Transform(body).MapUid == ground.Owner && _mobs.IsAlive(body)
                && TryComp<WGHoundComponent>(body, out var hound) && hound.Mood == WGHoundMood.Line && hound.Pack == pack.Number)
                here.Add(body);
        }

        return here;
    }

    /// <summary>Whether a hound has somebody to look at, to fight or to listen to.</summary>
    private bool Minds(EntityUid uid)
    {
        return CompOrNull<WGHoundComponent>(uid) is { Hears: not null } or { Stares: true } || Worst(uid).Value >= WGSuspicion.Stranger || Fights(uid);
    }

    /// <summary>The nearest blood to a place that a pack hasn't been to yet.</summary>
    private (EntityUid Of, Vector2 At, TimeSpan When)? Find(WGCathedralHoundsComponent hounds, WGHoundPack pack, Vector2 from)
    {
        (EntityUid, Vector2, TimeSpan)? best = null;
        var nearest = Smells;
        foreach (var (of, drops) in hounds.Blood)
        {
            var smelt = pack.Smelt.GetValueOrDefault(of);
            foreach (var (at, when) in drops)
            {
                if (when <= smelt || (at - from).Length() is var distance && distance >= nearest)
                    continue;

                nearest = (at - from).Length();
                best = (of, at, when);
            }
        }

        return best;
    }

    /// <summary>The point so many further along a trail, or the last of it. Null if it ends here or goes on too far off.</summary>
    private static (Vector2 At, TimeSpan When)? Next(WGCathedralHoundsComponent hounds, WGHoundTrail trail, int stride)
    {
        if (!hounds.Blood.TryGetValue(trail.Of, out var drops))
            return null;

        (Vector2 At, TimeSpan When)? next = null;
        var from = trail.At;
        foreach (var drop in drops)
        {
            if (drop.When <= trail.Bled)
                continue;

            if (stride-- == 0 || (drop.At - from).Length() > Unbroken)
                break;

            next = drop;
            from = drop.At;
        }

        return next;
    }

    private void Take(Entity<WGTimetableComponent> ground, WGHoundPack pack, List<EntityUid> here, (EntityUid Of, Vector2 At, TimeSpan When) found, TimeSpan now)
    {
        // The first point is where they go now, so it isn't behind them yet.
        pack.Trail = new WGHoundTrail { Of = found.Of, At = found.At, Bled = found.When - TimeSpan.FromTicks(1), Due = now };
        ground.Comp.Sent.Add(WGCathedralTimetable.Squads + pack.Number);
        foreach (var hound in here)
        {
            Busy(hound);
        }

        Log.Debug($"Pack {pack.Number} is on the trail of {ToPrettyString(found.Of)}.");
    }

    /// <summary>They have come to the end of it: they look about them for a while, and go home.</summary>
    private void Cast(Entity<WGTimetableComponent> ground, WGHoundPack pack, WGHoundTrail trail, TimeSpan now)
    {
        if (!trail.Cold)
        {
            trail.Cold = true;
            trail.Due = now + Casts;
        }
        else if (now >= trail.Due)
            GiveUp(ground, pack);
    }

    private void GiveUp(Entity<WGTimetableComponent> ground, WGHoundPack pack)
    {
        if (pack.Trail is not { } trail)
            return;

        pack.Trail = null;
        pack.Smelt[trail.Of] = trail.Bled;
        var squad = WGCathedralTimetable.Squads + pack.Number;
        ground.Comp.Sent.Remove(squad);
        foreach (var hound in Here(ground, pack, Lines(ground, squad).ToList()))
        {
            _commands.Clear(hound, Issuer);
        }
    }

    /// <summary>A pack nobody is near goes along the trail by the clock, and is there in the flesh a little way short of whoever it comes to.</summary>
    private void Unseen(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGCathedralHoundsComponent hounds, WGHoundPack pack, WGHoundTrail trail, List<int> left,
        TimeSpan now)
    {
        var at = trail.At - layer.Centre;
        if (_table.Nearest(at, ghosts: false) < WGTimetableSystem.Near && _table.IsUnseen(at) && !_squads.IsUnderShip(ground, trail.At))
        {
            for (var i = 0; i < left.Count; i++)
            {
                if (!_table.IsAway(ground, left[i]))
                    continue;

                var spot = _squads.Footing(ground, trail.At + new Vector2(i % 2 == 0 ? 0.7f : -0.7f, i / 2 * -0.9f));
                if (_table.Bring(ground, left[i], spot) is { } hound)
                    Busy(hound);
            }

            trail.Due = now;
            return;
        }

        if (now < trail.Due)
            return;

        if (Next(hounds, trail, 1) is not { } next || !_table.IsUnseen(next.At - layer.Centre))
        {
            Cast(ground, pack, trail, now);
            return;
        }

        trail.Due = now + TimeSpan.FromSeconds((next.At - trail.At).Length() / Trot);
        (trail.At, trail.Bled, trail.Cold) = (next.At, next.When, false);
    }
}
