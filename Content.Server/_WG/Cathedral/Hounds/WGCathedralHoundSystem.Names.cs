using System.Linq;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Remade.Betrayal;
using Content.Server.Chat.Systems;
using Content.Server.NPC.HTN;
using Content.Shared._Mono.Ships.Components;
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Hounds;

/// <summary>The hounds' names, on their collars and beds. Saying one aloud makes that hound stop for a while.</summary>
public sealed partial class WGCathedralHoundSystem
{
    /// <summary>Names in <c>hounds.ftl</c>: one for each bed.</summary>
    public const int Names = 16;

    /// <summary>Tiles from which a hound hears its name, and from which its collar can be read.</summary>
    private const float HearsName = 10f, Reads = 8f;

    private static readonly TimeSpan SitsFor = TimeSpan.FromSeconds(10);

    /// <summary>How often they look whether another animal has come.</summary>
    private static readonly TimeSpan BedsEvery = TimeSpan.FromSeconds(5);

    private TimeSpan _nextBeds;

    private void InitializeNames()
    {
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<WGRemadeRisenEvent>(OnRisen);
        SubscribeLocalEvent<WGHoundComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGHoundBedComponent, ExaminedEvent>(OnBedExamined);
        SubscribeLocalEvent<WGCollarsComponent, ExaminedEvent>(OnCollarsExamined);
    }

    private void NameThem(WGCathedralHoundsComponent hounds)
    {
        hounds.Names.AddRange(Enumerable.Range(1, Names).Select(number => Loc.GetString($"wg-cathedral-hound-name-{number}")));
        _random.Shuffle(hounds.Names);
    }

    /// <summary>Said aloud, a name stops the hound it belongs to. One that was somebody's this round goes with whoever says it.</summary>
    private void OnSpoke(EntitySpokeEvent args)
    {
        if (args.IsWhisper || args.Channel != null || !Mastered || !HasComp<WGCathedralVisitorComponent>(args.Source))
            return;

        var words = _words.Meant(args);
        var map = Transform(args.Source).MapUid;
        var at = At(args.Source);
        var all = EntityQueryEnumerator<WGHoundComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var hound, out var xform))
        {
            if (xform.MapUid != map || hound.Mood == WGHoundMood.With || !_mobs.IsAlive(uid) || (At(uid) - at).Length() > HearsName
                || !WGCathedralNewsSystem.Says(words, hound.Name) || !hound.Called.Add(args.Source))
                continue;

            Face(uid, args.Source);
            if (hound is { Taken: true, Mood: not WGHoundMood.Pen })
            {
                Join((uid, hound), args.Source, leads: false);
                _popup.PopupEntity(Loc.GetString("wg-cathedral-hound-knows", ("name", hound.Name)), uid, args.Source, PopupType.Medium);
                continue;
            }

            _popup.PopupEntity(Loc.GetString("wg-cathedral-hound-sits", ("name", hound.Name)), uid, args.Source, PopupType.Medium);
            if (hound.Mood == WGHoundMood.Pen)
                continue;

            hound.Hears = args.Source;
            hound.Sits = _timing.CurTime + SitsFor;
            _news.Put(uid, args.Source, 0f);
            _aggro.Forgive(uid, args.Source);
            _senses.Forget(uid, args.Source);
            Busy(uid);
            Still((uid, hound), true);
        }
    }

    /// <summary>An animal with a name of its own that the Coda takes has a place in the Kennel from then on.</summary>
    private void OnRisen(ref WGRemadeRisenEvent args)
    {
        if (!HasOwnName(args.Corpse))
            return;

        var name = Name(args.Corpse);

        var all = EntityQueryEnumerator<WGCathedralHoundsComponent>();
        while (all.MoveNext(out _, out var hounds))
        {
            // One behind the third gate, if nobody has read its collar yet; else the next that is let out.
            var pens = EntityQueryEnumerator<WGHoundComponent>();
            Entity<WGHoundComponent>? one = null;
            while (pens.MoveNext(out var uid, out var hound))
            {
                if (hound is { Mood: WGHoundMood.Pen, Taken: false } && _mobs.IsAlive(uid) && !_eyes.On(uid) && (one == null || hound.Pen == 2))
                    one = (uid, hound);
            }

            if (one is not { } found)
            {
                hounds.Taken.Add(name);
                continue;
            }

            // Unless one was made up for it when it came.
            var madeUp = EntityQuery<WGHoundBedComponent>().Any(bed => bed.Name == name);
            var beds = EntityQueryEnumerator<WGHoundBedComponent>();
            while (!madeUp && beds.MoveNext(out _, out var bed))
            {
                if (bed.Name == found.Comp.Name)
                    bed.Name = name;
            }

            (found.Comp.Name, found.Comp.Taken) = (name, true);
            found.Comp.Called.Clear();
        }
    }

    /// <summary>Makes a bed for every named animal that comes to the world, played or not.</summary>
    private void MakeUp(EntityUid ground, TimeSpan now)
    {
        if (now < _nextBeds || !Mastered)
            return;

        _nextBeds = now + BedsEvery;
        foreach (var (_, mob) in _world.Visitors())
        {
            if (!HasComp<GhostComponent>(mob))
                MakeUp(mob);
        }

        var pets = EntityQueryEnumerator<HTNComponent, MobStateComponent, TransformComponent>();
        while (pets.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.MapUid == ground && HasComp<VesselComponent>(xform.GridUid))
                MakeUp(uid);
        }
    }

    /// <summary>Has one of the beds that are left be somebody's. Whether there is one with their name on it now.</summary>
    public bool MakeUp(EntityUid animal)
    {
        if (!HasOwnName(animal) || HasComp<WGHoundComponent>(animal) || !_mobs.IsAlive(animal))
            return false;

        var name = Name(animal);
        WGHoundBedComponent? empty = null;
        var beds = EntityQueryEnumerator<WGHoundBedComponent>();
        while (beds.MoveNext(out _, out var bed))
        {
            if (bed.Name == name)
                return true;

            if (bed.Name.Length == 0)
                empty ??= bed;
        }

        if (empty == null)
            return false;

        empty.Name = name;
        return true;
    }

    /// <summary>Whether something is an animal that somebody has named.</summary>
    private bool HasOwnName(EntityUid uid) => _news.IsAnimal(uid) && Name(uid) is { Length: > 0 } name && char.IsUpper(name[0]);

    private void OnExamined(Entity<WGHoundComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Name.Length > 0 && Transform(ent).Coordinates.TryDistance(EntityManager, Transform(args.Examiner).Coordinates, out var distance) && distance <= Reads)
            args.PushMarkup(Loc.GetString("wg-cathedral-hound-collar", ("name", FormattedMessage.EscapeText(ent.Comp.Name))));
    }

    private void OnCollarsExamined(Entity<WGCollarsComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var names = EntityQuery<WGHoundComponent>().Where(hound => hound.Taken).Select(hound => hound.Name)
            .Concat(EntityQuery<WGCathedralHoundsComponent>().SelectMany(hounds => hounds.Taken)).Distinct().Select(FormattedMessage.EscapeText).ToList();
        if (names.Count > 0)
            args.PushMarkup(Loc.GetString("wg-cathedral-hound-collars", ("names", string.Join(", ", names)), ("count", names.Count)));
    }

    private void OnBedExamined(Entity<WGHoundBedComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Name.Length > 0 && args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString(ent.Comp.Name == Name(args.Examiner) ? "wg-cathedral-hound-bed-yours" : "wg-cathedral-hound-bed", ("name", FormattedMessage.EscapeText(ent.Comp.Name))));
    }
}
