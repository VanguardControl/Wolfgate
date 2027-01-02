using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Beds;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server._WG.Numob;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Hounds;

/// <summary>A turned Kennel, by its altar or by feeding the pens: no hound hunts visitors, and two follow whoever did it and find their crew.</summary>
public sealed partial class WGCathedralHoundSystem
{
    /// <summary>Pieces of meat the pens have to have had from strangers.</summary>
    public const int Meals = 8;

    /// <summary>Hounds that go with whoever turned it.</summary>
    private const int Given = 2;

    /// <summary>Tiles from the altar to whoever turned it; to one who is down and may be led to; that a hound goes ahead before it waits.</summary>
    private const float AtAltar = 4f, Leads = 90f, Ahead = 9f;

    private static readonly TimeSpan LeadEvery = TimeSpan.FromSeconds(3);
    private static readonly ProtoId<TagPrototype>[] Meat = { "Meat", "WGGameMeat" };
    private static readonly SoundSpecifier Eats = new SoundCollectionSpecifier("eating");

    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGCathedralBedSystem _beds = default!;
    [Dependency] private WGCathedralCellSystem _cells = default!;

    private void InitializeTurned()
    {
        SubscribeLocalEvent<WGHoundGateComponent, InteractUsingEvent>(OnGateFed);
    }

    /// <summary>Meat held through the bars.</summary>
    private void OnGateFed(Entity<WGHoundGateComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tags.HasAnyTag(args.Used, Meat) || !TryComp<WGChapelPartComponent>(ent, out var gate) || gate.Kind != WGCathedralChapelKind.Kennel || _world.IsChoir(args.User)
            || !_chapels.TryGet(WGCathedralChapelKind.Kennel, out var ground, out var kennel) || kennel.State != WGChapelState.Stands
            || !TryComp<WGCathedralHoundsComponent>(ground, out var hounds) || Behind(gate.Index).FirstOrDefault() is not { Comp: not null } hound)
            return;

        args.Handled = true;
        hounds.Fed++;
        _audio.PlayPvs(Eats, ent);
        _popup.PopupEntity(Loc.GetString(hounds.Fed < Meals ? "wg-cathedral-hound-eats" : "wg-cathedral-hound-eaten", ("name", hound.Comp.Name)), ent, args.User);
        QueueDel(args.Used);
        if (hounds.Fed >= Meals)
            _chapels.TurnFor(WGCathedralChapelKind.Kennel, args.User);
    }

    /// <summary>The living hounds behind a gate, or behind any.</summary>
    private IEnumerable<Entity<WGHoundComponent>> Behind(int? pen = null)
    {
        var all = EntityQueryEnumerator<WGHoundComponent>();
        while (all.MoveNext(out var uid, out var hound))
        {
            if (hound.Mood == WGHoundMood.Pen && (pen == null || hound.Pen == pen) && _mobs.IsAlive(uid))
                yield return (uid, hound);
        }
    }

    /// <summary>The Kennel has changed hands.</summary>
    private void Turn(ref WGCathedralChapelEvent args)
    {
        if (TryComp<WGCathedralHoundsComponent>(args.Ground, out var hounds))
            hounds.Fed = 0;

        if (args.Chapel.State != WGChapelState.Turned)
        {
            // Those that were given are called back, if anybody is there to do it.
            var given = EntityQueryEnumerator<WGHoundComponent>();
            while (given.MoveNext(out var uid, out var hound))
            {
                if (!hound.Leads)
                    continue;

                // One that was taken away has nobody left to go with, and nowhere to go back to.
                if (!_world.OnWorld(Transform(uid).MapUid))
                    QueueDel(uid);
                else
                    Loosen((uid, hound));
            }

            return;
        }

        if (args.Chapel.TurnedBy is not { } by || TerminatingOrDeleted(by))
            return;

        // The gates are shut. They are on this side of them all the same.
        var ground = args.Ground.Owner;
        var spots = WGCathedralChapelSystem.Places(args.Ground.Comp, WGCathedralChapelKind.Kennel, WGCathedralPostKind.Station)
            .Select(place => new EntityCoordinates(ground, _maps.GridTileToWorldPos(place.Grid, Comp<MapGridComponent>(place.Grid), place.Tile))).ToArray();
        foreach (var hound in Behind().OrderBy(hound => (At(hound) - At(by)).LengthSquared()).Take(Given).ToArray())
        {
            if (spots.Length > 0)
                _transform.SetCoordinates(hound, spots.MinBy(spot => (spot.Position - At(hound)).LengthSquared()));
            Join(hound, by, leads: true);
        }

        _popup.PopupEntity(Loc.GetString("wg-cathedral-hound-given"), by, by, PopupType.Medium);
    }

    /// <summary>Has a hound go with somebody from now on.</summary>
    private void Join(Entity<WGHoundComponent> hound, EntityUid of, bool leads)
    {
        (hound.Comp.Mood, hound.Comp.Of, hound.Comp.Leads, hound.Comp.Pen, hound.Comp.Pack, hound.Comp.Hears) = (WGHoundMood.With, of, leads, -1, -1, null);
        _news.Put(hound, of, 0f);
        if (TryComp<WGTimetableWalkerComponent>(hound, out var walker))
        {
            _table.Lose((hound, walker));
            _table.Release((hound, walker));
        }

        // They go through doors with whoever they are with. A pack on the roads has nobody to open one for it.
        UseDoors(hound);
        Still(hound, false);
        hound.Comp.NextLead = TimeSpan.Zero;
    }

    /// <summary>What a hound does that is with somebody: it keeps by them, or goes ahead to one of theirs who is down.</summary>
    private void Accompany(Entity<WGHoundComponent> ent, TimeSpan now)
    {
        if (ent.Comp.Of is not { } of || TerminatingOrDeleted(of))
        {
            _commands.Clear(ent, Issuer);
            Loosen(ent);
            return;
        }

        // Up a stair, or aboard, it goes after them first.
        _along.With(ent, of, 2.5f, Issuer);
        if (_along.IsBehind(ent))
            return;

        if (Transform(of).MapUid != Transform(ent).MapUid)
        {
            // It waits where they went.
            _commands.Clear(ent, Issuer);
            return;
        }

        if (now < ent.Comp.NextLead)
            return;

        ent.Comp.NextLead = now + LeadEvery;
        // Across the door of whoever was put to bed, until they are up.
        if (_beds.DoorOf(of) is { } door)
        {
            _commands.Command(ent, (_transform.ToMapCoordinates(door).Position - At(ent)).Length() > 1.2f
                ? MobCommand.MoveTo(door, 0.6f, fight: false, issuer: Issuer, priority: MobCommand.Encounter)
                : MobCommand.StandDown(LeadEvery + LeadEvery, Issuer, MobCommand.Encounter));
            return;
        }

        if (ent.Comp.Leads && (Captive(of) ?? Down(of)) is { } found)
        {
            if ((At(ent) - At(of)).Length() > Ahead)
            {
                _commands.Command(ent, MobCommand.StandDown(LeadEvery, Issuer, MobCommand.Encounter));
                Face(ent, of);
            }
            else
                _commands.Command(ent, MobCommand.MoveTo(found, 1.8f, fight: false, issuer: Issuer, priority: MobCommand.Encounter));

            return;
        }

        if (_commands.Kind(ent) != MobCommandKind.Follow)
            _commands.Command(ent, MobCommand.Follow(of, 2.5f, issuer: Issuer, priority: MobCommand.Encounter));
    }

    /// <summary>In front of the nearest cell that somebody is kept in, unless whoever a hound is with stands there already.</summary>
    private EntityCoordinates? Captive(EntityUid of)
    {
        var map = Transform(of).MapUid;
        var from = At(of);
        (EntityCoordinates? At, float Distance) best = (null, float.MaxValue);
        var kept = EntityQueryEnumerator<WGCathedralPrisonerComponent>();
        while (kept.MoveNext(out var uid, out _))
        {
            if (uid == of || !_mobs.IsAlive(uid) || _world.Belongs(uid) || _cells.Of(uid) is not { } cell || _transform.GetMap(cell.Front) != map)
                continue;

            var distance = (_transform.ToMapCoordinates(cell.Front).Position - from).Length();
            if (distance > 3f && distance < best.Distance)
                best = (cell.Front, distance);
        }

        return best.At;
    }

    /// <summary>The nearest visitor who lies somewhere on the ground with nobody by them.</summary>
    private EntityCoordinates? Down(EntityUid of)
    {
        var map = Transform(of).MapUid;
        var from = At(of);
        (EntityUid? Who, float Distance) best = (null, Leads);
        foreach (var (_, mob) in _world.Visitors())
        {
            if (mob == of || !HasComp<MobStateComponent>(mob) || !_mobs.IsCritical(mob) || Transform(mob).MapUid != map || _world.Belongs(mob))
                continue;

            var distance = (At(mob) - from).Length();
            if (distance is > 3f && distance < best.Distance)
                best = (mob, distance);
        }

        return best.Who is { } who ? Transform(who).Coordinates : null;
    }
}
