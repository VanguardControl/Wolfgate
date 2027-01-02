using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Folding;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Lattice;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.Flash.Components;
using Content.Shared.Nutrition;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.Strange;

public sealed partial class WGOneRoomSystem
{
    /// <summary>Those at the table.</summary>
    private const int Company = 5;

    /// <summary>Which of a squad come when it isn't laid: whoever has the lantern, and the two without a gun.</summary>
    private static readonly int[] Ranks = { 0, 1, 3 };

    /// <summary>What a full breath in a seat costs.</summary>
    private const float Seat = 10f;

    /// <summary>Lines in <c>strange.ftl</c> for those at the table.</summary>
    private const int Lines = 8;

    /// <summary>Tiles that something may be from where it was laid and still be there.</summary>
    private const float Stirred = 0.6f;

    /// <summary>When the last of them leaves after a weapon is drawn, when the beadles come, and when the room resets.</summary>
    private static readonly TimeSpan Left = TimeSpan.FromSeconds(12), Come = TimeSpan.FromSeconds(9), Settles = TimeSpan.FromSeconds(20);

    private static readonly EntProtoId Cup = "WGCathedralRoomCup", Bread = "WGCathedralRoomBread";
    private const string Nobody = "WGCathedralChairNobody";

    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private NPCSteeringSystem _steering = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private double _t;

    /// <summary>Finds the chairs at the table.</summary>
    private void Furnish(Entity<WGOneRoomComponent> room)
    {
        foreach (var chair in _lookup.GetEntitiesInRange<StrapComponent>(new EntityCoordinates(room.Comp.Level, room.Comp.Middle), Half.X))
        {
            var xform = Transform(chair);
            if (!IsIn(room, xform.MapUid, _transform.GetWorldPosition(xform)))
                continue;

            EnsureComp<WGFoldExemptComponent>(chair);
            if (MetaData(chair).EntityPrototype?.ID == Nobody)
                room.Comp.Head = chair;
            else
                room.Comp.Places.Add(new WGRoomPlace { Chair = chair, Table = xform.Coordinates.Offset(xform.LocalRotation.ToWorldVec() * 0.78f) });
        }

        room.Comp.Places.Sort((a, b) => Off(a).CompareTo(Off(b)));

        float Off(WGRoomPlace place) => (_transform.GetWorldPosition(place.Chair) - room.Comp.Middle).LengthSquared();
    }

    /// <summary>Has the table laid and everybody at it before somebody comes in to an empty room, and remembers whose place is kept for them.</summary>
    private void Welcome(Entity<WGOneRoomComponent> room, EntityUid mob, TimeSpan now)
    {
        var first = !_occupied && !_inside.Any(one => Counts(one.Mob));
        if (CompOrNull<WGPlaceKeptComponent>(mob)?.Name is { } name)
            room.Comp.Last = name;

        room.Comp.Seen = now;
        room.Comp.Owes = true;
        if (!first || room.Comp.Broken != null || !Counts(mob))
            return;

        Gather(room, now);
        Lay(room, 1, true);
    }

    /// <summary>Has some of the Shard's people sit at the table.</summary>
    private void Gather(Entity<WGOneRoomComponent> room, TimeSpan now)
    {
        room.Comp.Guests.RemoveAll(guest => TerminatingOrDeleted(guest));
        if (room.Comp.Guests.Count > 0 || !_table.TryGetTable(out var ground))
            return;

        // One to every other chair, and the first beside the door is anybody's.
        for (var i = 0; i < room.Comp.Places.Count && room.Comp.Guests.Count < Company; i += 2)
        {
            var chair = room.Comp.Places[i].Chair;
            if (TerminatingOrDeleted(chair) || CompOrNull<StrapComponent>(chair)?.BuckledEntities.Count > 0)
                continue;

            var guest = _table.MakePilgrim(ground.Value, _random.Next(100000), Transform(chair).Coordinates);
            if (TryComp<HTNComponent>(guest, out var htn))
                _htn.SetHTNEnabled((guest, htn), false);
            _table.SetEyes(guest, false);
            _buckle.TryBuckle(guest, guest, chair, popup: false);
            room.Comp.Guests.Add(guest);
        }

        room.Comp.NextLine = now + TimeSpan.FromSeconds(_random.NextFloat(8f, 14f));
    }

    /// <summary>Everything about the table and those in the room.</summary>
    private void Host(Entity<WGOneRoomComponent> room, TimeSpan now)
    {
        var t = WGCathedralBreath.At(now);
        var turned = t < _t;
        _t = t;
        var people = _inside.Where(one => Counts(one.Mob)).Select(one => one.Mob).ToList();
        if (people.Count > 0)
            room.Comp.Seen = now;
        else if (now - room.Comp.Seen > Settles)
        {
            Tidy(room);
            return;
        }

        Sit(room, now);
        if (room.Comp.Broken is { } broken)
        {
            Clear(room, people, broken, now);
            return;
        }

        if (people.FirstOrDefault(mob => _news.IsArmed(mob)) is { Valid: true } armed)
        {
            Break(room, armed, now);
            return;
        }

        if (room.Comp.Guests.Any(guest => TerminatingOrDeleted(guest) || !_mobs.IsAlive(guest) || HasComp<FlashedComponent>(guest)
            || CompOrNull<DamageableComponent>(guest)?.TotalDamage > 0))
        {
            Break(room, people.FirstOrDefault(), now);
            return;
        }

        if (turned || room.Comp.Owes)
            Lay(room, people.Count, false);

        if (now < room.Comp.NextLine || people.Count == 0 || room.Comp.Guests.Count == 0)
            return;

        room.Comp.NextLine = now + TimeSpan.FromSeconds(_random.NextFloat(18f, 34f));
        room.Comp.Line = (room.Comp.Line + _random.Next(1, Lines)) % Lines;
        _table.Say(_random.Pick(room.Comp.Guests), Loc.GetString($"wg-cathedral-room-{room.Comp.Line + 1}"));
    }

    /// <summary>Lays the table for those in the room and one more. Things in view wait until nobody looks.</summary>
    private void Lay(Entity<WGOneRoomComponent> room, int people, bool unseen)
    {
        room.Comp.Owes = false;
        var need = Math.Min(room.Comp.Guests.Count + people + 1, room.Comp.Places.Count);
        // Those who were at the table already have the places they sit in. The rest are laid from the middle.
        var order = room.Comp.Places.OrderByDescending(place => CompOrNull<StrapComponent>(place.Chair)?.BuckledEntities.Count > 0).ToList();
        for (var i = 0; i < order.Count; i++)
        {
            var place = order[i];
            if (TerminatingOrDeleted(place.Chair))
                continue;

            var name = i == need - 1 ? room.Comp.Last : null;
            var (cup, bread) = (Stands(place.Cup, place.Table), Stands(place.Bread, place.Table));
            if (i < need ? cup && bread && (name == null || Name(place.Cup!.Value) == CupOf(name)) : !cup && !bread)
                continue;

            if (!unseen && _eyes.On(place.Chair))
            {
                room.Comp.Owes = true;
                continue;
            }

            if (i >= need)
            {
                Remove(place);
                continue;
            }

            if (!cup)
                place.Cup = SpawnAttachedTo(Cup, place.Table.Offset(new Vector2(0.18f, 0.04f)));
            if (!bread)
                place.Bread = SpawnAttachedTo(Bread, place.Table.Offset(new Vector2(-0.14f, 0f)));
            if (name != null)
                _meta.SetEntityName(place.Cup!.Value, CupOf(name));
        }
    }

    private string CupOf(string name) => Loc.GetString("wg-cathedral-room-cup", ("name", name));

    private bool Stands(EntityUid? thing, EntityCoordinates at)
    {
        return thing is { } uid && !TerminatingOrDeleted(uid) && _transform.InRange(Transform(uid).Coordinates, at, Stirred) && !_containers.IsEntityInContainer(uid);
    }

    private void Remove(WGRoomPlace place)
    {
        if (Stands(place.Cup, place.Table))
            QueueDel(place.Cup);
        if (Stands(place.Bread, place.Table))
            QueueDel(place.Bread);
        (place.Cup, place.Bread) = (null, null);
    }

    /// <summary>What it is to sit there, and what it is to sit at the head.</summary>
    private void Sit(Entity<WGOneRoomComponent> room, TimeSpan now)
    {
        EntityUid? head = null;
        foreach (var (mob, inside) in _inside)
        {
            if (CompOrNull<BuckleComponent>(mob)?.BuckledTo is not { } chair)
            {
                inside.Sat = null;
                continue;
            }

            if (chair == room.Comp.Head)
                head = mob;
            if (now - (inside.Sat ??= now) < TimeSpan.FromSeconds(WGCathedralBreath.Length))
                continue;

            inside.Sat = now;
            _drift.Add(mob, Seat, WGDriftFlavour.Unmooring);
        }

        if (head == room.Comp.Taken)
            return;

        room.Comp.Taken = head;
        foreach (var guest in room.Comp.Guests)
        {
            if (TerminatingOrDeleted(guest))
                continue;

            _table.SetEyes(guest, head != null);
            // Buckled, they can't turn by themselves.
            if (head is { } mob)
                _transform.SetWorldRotation(guest, (_transform.GetWorldPosition(mob) - _transform.GetWorldPosition(guest)).ToWorldAngle());
            else if (CompOrNull<BuckleComponent>(guest)?.BuckledTo is { } chair)
                _transform.SetWorldRotation(guest, _transform.GetWorldRotation(chair));
        }

        if (head is { } one)
            _popup.PopupEntity(Loc.GetString("wg-cathedral-room-head"), one, one, PopupType.Medium);
    }

    /// <summary>Somebody has drawn, or done worse. They all get up, and go out by all the doors.</summary>
    private void Break(Entity<WGOneRoomComponent> room, EntityUid by, TimeSpan now)
    {
        room.Comp.Broken = now;
        room.Comp.NextLine = now;
        room.Comp.By = by.Valid ? by : null;
        var free = room.Comp.Ways.ToList();
        var said = false;
        foreach (var guest in room.Comp.Guests)
        {
            if (TerminatingOrDeleted(guest) || !_mobs.IsAlive(guest) || free.Count == 0)
                continue;

            _buckle.TryUnbuckle(guest, guest, popup: false);
            _table.SetEyes(guest, true);
            var at = _transform.GetWorldPosition(guest);
            var way = free.MinBy(one => (one.InsideAt - at).LengthSquared())!;
            free.Remove(way);
            Open(way.Inside);
            way.Shuts = now + Left;
            _steering.Register(guest, new EntityCoordinates(room.Comp.Level, way.InsideAt));
            if (said)
                continue;

            said = true;
            _table.Say(guest, Loc.GetString("wg-cathedral-room-broken"));
        }
    }

    /// <summary>Those at the table go. Then the doors open again.</summary>
    private void Clear(Entity<WGOneRoomComponent> room, List<EntityUid> people, TimeSpan broken, TimeSpan now)
    {
        for (var i = room.Comp.Guests.Count - 1; i >= 0; i--)
        {
            var guest = room.Comp.Guests[i];
            if (!TerminatingOrDeleted(guest))
            {
                // Whoever was killed there stays where they lie.
                if (!_mobs.IsAlive(guest))
                    continue;

                var at = _transform.GetWorldPosition(guest);
                if (now - broken < Left && !room.Comp.Ways.Any(way => (way.InsideAt - at).Length() < 0.75f))
                    continue;

                QueueDel(guest);
            }

            room.Comp.Guests.RemoveAt(i);
        }

        if (now - broken < Come || people.Count == 0 || !_table.TryGetTable(out var ground))
            return;

        if (room.Comp.Beadles.Count > 0)
        {
            Remind(room, people, now);
            return;
        }

        var from = _transform.GetWorldPosition(room.Comp.By is { } by && people.Contains(by) ? by : people[0]);
        foreach (var (way, rank) in room.Comp.Ways.OrderByDescending(way => (way.InsideAt - from).LengthSquared()).Zip(Ranks))
        {
            Open(way.Inside);
            var ev = new WGBeadleBodyEvent(ground.Value, -1, rank, new EntityCoordinates(room.Comp.Level, way.InsideAt + way.RoomWard * 0.6f));
            RaiseLocalEvent(ref ev);
            if (ev.Body is not { } beadle)
                continue;

            room.Comp.Beadles.Add(beadle);
        }

        Remind(room, people, now);
    }

    /// <summary>Beadles in there are after everybody who is, for as long as they are.</summary>
    private void Remind(Entity<WGOneRoomComponent> room, List<EntityUid> people, TimeSpan now)
    {
        if (now < room.Comp.NextLine)
            return;

        room.Comp.NextLine = now + TimeSpan.FromSeconds(5);
        foreach (var beadle in room.Comp.Beadles)
        {
            if (TerminatingOrDeleted(beadle))
                continue;

            foreach (var mob in people)
            {
                _news.Put(beadle, mob, WGSuspicion.Most);
                _crew.Grudge(beadle, mob);
            }
        }
    }

    /// <summary>With nobody in there it is as it was: the table laid for one, and nobody who isn't a guest.</summary>
    private void Tidy(Entity<WGOneRoomComponent> room)
    {
        if (room.Comp.Guests.Count == 0 && room.Comp.Beadles.Count == 0 && room.Comp.Broken == null)
            return;

        foreach (var one in room.Comp.Guests.Concat(room.Comp.Beadles))
        {
            // One that was dragged out is somebody's to deal with.
            if (!TerminatingOrDeleted(one) && Transform(one) is var xform && IsIn(room.Comp, xform.MapUid, _transform.GetWorldPosition(xform)))
                QueueDel(one);
        }

        room.Comp.Guests.Clear();
        room.Comp.Beadles.Clear();
        (room.Comp.Broken, room.Comp.By, room.Comp.Taken) = (null, null, null);
        foreach (var place in room.Comp.Places)
        {
            Remove(place);
        }

        foreach (var way in room.Comp.Ways)
        {
            way.Shuts ??= _timing.CurTime;
        }
    }

    private void OnEaten(Entity<WGWarmBreadComponent> ent, ref AfterFullyEatenEvent args)
    {
        var eater = ent.Comp.Eats is { } eats && !TerminatingOrDeleted(eats) ? eats : args.User;
        _damage.TryChangeDamage(eater, ent.Comp.Mends, true, false);
        if (!_world.Belongs(eater))
            _drift.Add(eater, ent.Comp.Drift, WGDriftFlavour.Unmooring);
    }
}
