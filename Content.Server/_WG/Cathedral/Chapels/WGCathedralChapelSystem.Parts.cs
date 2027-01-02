using System.Linq;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Numob;
using Content.Shared.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Chapels;

/// <summary>The parts a chapel hangs on. A cut part goes at the end of the breath if a visitor is looking, and is whole again if not.</summary>
public sealed partial class WGCathedralChapelSystem
{
    /// <summary>Seconds of the stroke that somebody has to look at a part for it to go, and between two looks to see if they do.</summary>
    private const float Looked = 2f, Asks = 0.25f;

    /// <summary>Tiles from which a part has to be looked at on the evening every lamp is out.</summary>
    private const int InTheDark = 3;

    /// <summary>What a part going, and the whole chapel, count for with the garrison.</summary>
    private const float PartNoise = 10f, BrokenNoise = 30f;

    /// <summary>Tiles from a part within which it is heard as something near.</summary>
    private const float HeardNear = 24f;

    /// <summary>The masons' work on one chapel, in seconds of the world being under.</summary>
    public const float Mending = 45f * 60f;

    /// <summary>The share of it that is done as a round begins on a chapel that was broken in the last.</summary>
    private const float Recalled = 0.5f;

    private static readonly EntProtoId Scaffolding = "WGCathedralScaffolding", Reminder = "WGCathedralReminder";

    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private FlammableSystem _fire = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private WGCathedralAshSystem _ash = default!;
    [Dependency] private WGCathedralCanonSystem _canon = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGLastBlowSystem _blows = default!;
    [Dependency] private WGPenitentSystem _penitents = default!;

    /// <summary>Chapels where this stroke has counted already.</summary>
    private readonly HashSet<WGCathedralChapel> _counted = new();
    private bool _held;
    private TimeSpan _nextAsk;

    private void InitializeParts()
    {
        SubscribeLocalEvent<WGChapelPartComponent, DamageChangedEvent>(OnPartDamaged);
        SubscribeLocalEvent<WGChapelPartComponent, InteractUsingEvent>(OnPartUsing);
        SubscribeLocalEvent<WGChapelPartComponent, WGPartCutDoAfterEvent>(OnPartCut);
        SubscribeLocalEvent<WGChapelPartComponent, ExaminedEvent>(OnPartExamined);
    }

    private void FindParts(Entity<WGCathedralLandComponent> ground, WGCathedralChapel chapel)
    {
        if (Places(ground.Comp, chapel.Kind, WGCathedralPostKind.Hung).FirstOrDefault().Entity is { } hung)
            chapel.Hung = Piece(hung);
        foreach (var place in Places(ground.Comp, chapel.Kind, WGCathedralPostKind.Part).OrderBy(place => place.Number))
        {
            if (place.Entity is not { } uid || !TryComp<WGChapelPartComponent>(uid, out var comp))
                continue;

            var index = place.Number - 1;
            while (chapel.Parts.Count <= index)
            {
                chapel.Parts.Add(new WGChapelPart { Index = chapel.Parts.Count });
            }

            (comp.Kind, comp.Index) = (chapel.Kind, index);
            chapel.Parts[index].Pieces.Add(Piece(uid));
        }
    }

    private WGChapelPiece Piece(EntityUid uid)
    {
        var xform = Transform(uid);
        return new WGChapelPiece { Uid = uid, Proto = MetaData(uid).EntityPrototype!.ID, At = xform.Coordinates, Turn = xform.LocalRotation };
    }

    private bool TryPart(Entity<WGChapelPartComponent> ent, out Entity<WGCathedralLandComponent> ground, out WGCathedralChapel chapel, out WGChapelPart part)
    {
        (chapel, part) = (default!, default!);
        if (!TryGet(ent.Comp.Kind, out ground, out var found) || ent.Comp.Index >= found.Parts.Count)
            return false;

        (chapel, part) = (found, found.Parts[ent.Comp.Index]);
        return part.Pieces.Exists(piece => piece.Uid == ent.Owner);
    }

    private void OnPartDamaged(Entity<WGChapelPartComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta || ent.Comp.Strength is not { } strength || !TryPart(ent, out _, out _, out var part)
            || part.State != WGPartState.Whole)
            return;

        part.Damage += delta.GetTotal().Float();
        if (part.Damage >= strength)
            Cut(ent, part, _blows.TryWho(ent, args.Origin, out var by) ? by : null);
    }

    private void OnPartUsing(Entity<WGChapelPartComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryPart(ent, out _, out _, out var part) || part.State != WGPartState.Whole)
            return;

        foreach (var (quality, seconds) in ent.Comp.Tools)
        {
            if (!_tools.HasQuality(args.Used, quality))
                continue;

            args.Handled = _tools.UseTool(args.Used, args.User, ent, seconds, quality, new WGPartCutDoAfterEvent());
            return;
        }
    }

    private void OnPartCut(Entity<WGChapelPartComponent> ent, ref WGPartCutDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !TryPart(ent, out _, out _, out var part) || part.State != WGPartState.Whole)
            return;

        args.Handled = true;
        Cut(ent, part, args.User);
    }

    private void OnPartExamined(Entity<WGChapelPartComponent> ent, ref ExaminedEvent args)
    {
        if (!TryPart(ent, out _, out _, out var part))
            return;

        if (part.State == WGPartState.Through)
            args.PushMarkup(Loc.GetString("wg-cathedral-part-examine-through"));
        else if (part.Healed)
            args.PushMarkup(Loc.GetString("wg-cathedral-part-examine-healed"));
        else if (part.Damage > 0f || part.Burned > 0f)
            args.PushMarkup(Loc.GetString("wg-cathedral-part-examine-begun"));
    }

    /// <summary>Somebody has got through a part. It holds.</summary>
    private void Cut(Entity<WGChapelPartComponent> ent, WGChapelPart part, EntityUid? by)
    {
        part.State = WGPartState.Through;
        part.Healed = false;
        Show(part);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-part-through"), ent, PopupType.Medium);
        if (by is not { } mob)
            return;

        _news.Heard(mob, WGSuspicion.Broke, WGSuspicion.WordReach);
        // Upstairs nobody is there to hear it, and the chapel knows all the same.
        _penitents.Shun(_numob.Attacker(mob));
    }

    private void Show(WGChapelPart part)
    {
        foreach (var piece in part.Pieces)
        {
            if (piece.Uid is { } uid)
                _appearance.SetData(uid, WGPartVisuals.State, part.State);
        }
    }

    private void UpdateParts(Entity<WGCathedralLandComponent> ground, WGCathedralChapelsComponent chapels, TimeSpan now, float frameTime)
    {
        // By the clock, whether or not there is anybody to ring for it.
        var held = WGCathedralBreath.Held(WGCathedralBreath.At(now));
        if (held != _held)
        {
            _held = held;
            _nextAsk = now;
            _counted.Clear();
            foreach (var chapel in chapels.Chapels)
            {
                foreach (var part in chapel.Parts)
                {
                    if (!held && part.State == WGPartState.Through && part.Seen <= 0f)
                        Heal(part);
                    part.Seen = 0f;
                }

                if (!chapel.Parts.Exists(part => part.State == WGPartState.Through))
                    chapel.Strokes = 0;
            }
        }

        foreach (var chapel in chapels.Chapels)
        {
            foreach (var part in chapel.Parts)
            {
                if (part.State == WGPartState.Whole)
                    Burn(part, frameTime);
            }
        }

        if (!held || now < _nextAsk)
            return;

        _nextAsk = now + TimeSpan.FromSeconds(Asks);
        var near = _feasts.On?.Dark == true ? InTheDark : WGCathedralEyesSystem.Across;
        foreach (var chapel in chapels.Chapels)
        {
            foreach (var part in chapel.Parts)
            {
                if (part.State != WGPartState.Through || !part.Pieces.Exists(piece => piece.Uid is { } uid && !TerminatingOrDeleted(uid) && _eyes.On(uid, near)))
                    continue;

                // One gives on each stroke, or after some of them if there is a crowd. The others stay cut for as long as somebody looks.
                part.Seen += Asks;
                if (part.Seen < Looked || !_counted.Add(chapel))
                    continue;

                var left = WGCathedralCrowd.Strokes(_world.Crowd()) - ++chapel.Strokes;
                if (left > 0)
                {
                    _popup.PopupCoordinates(Loc.GetString("wg-cathedral-part-shifts", ("left", left)), part.Pieces[0].At, PopupType.Large);
                    continue;
                }

                chapel.Strokes = 0;
                Give(ground, chapel, part);
            }
        }
    }

    private void Burn(WGChapelPart part, float frameTime)
    {
        foreach (var piece in part.Pieces)
        {
            if (piece.Uid is not { } uid || !TryComp<FlammableComponent>(uid, out var fire) || !fire.OnFire || !TryComp<WGChapelPartComponent>(uid, out var comp)
                || comp.Burns is not { } burns)
                continue;

            part.Burned += frameTime;
            if (part.Burned >= burns)
                Cut((uid, comp), part, null);
            return;
        }
    }

    /// <summary>Nobody saw it. It was never cut.</summary>
    private void Heal(WGChapelPart part)
    {
        part.State = WGPartState.Whole;
        part.Damage = part.Burned = 0f;
        part.Healed = true;
        foreach (var piece in part.Pieces)
        {
            if (piece.Uid is not { } uid)
                continue;

            if (TryComp<DamageableComponent>(uid, out var damage))
                _damage.SetAllDamage(uid, damage, 0);
            if (HasComp<FlammableComponent>(uid))
                _fire.Extinguish(uid);
        }

        Show(part);
    }

    /// <summary>A part goes, before somebody's eyes.</summary>
    private void Give(Entity<WGCathedralLandComponent> ground, WGCathedralChapel chapel, WGChapelPart part)
    {
        part.State = WGPartState.Gone;
        var at = part.Pieces[0].At;
        SoundSpecifier? sound = null;
        foreach (var piece in part.Pieces)
        {
            if (piece.Uid is not { } uid)
                continue;

            sound ??= CompOrNull<WGChapelPartComponent>(uid)?.Goes;
            Remove(piece, uid);
        }

        var place = _transform.ToMapCoordinates(at);
        Sound(sound, at, place);
        _popup.PopupCoordinates(Loc.GetString("wg-cathedral-part-gone"), at, PopupType.Large);
        _garrison.Noise(place.Position, PartNoise);

        var broken = chapel.Parts.TrueForAll(one => one.State == WGPartState.Gone);
        Log.Info($"Part {part.Index + 1} of the {chapel.Kind} is gone{(broken ? ", and the chapel with it" : string.Empty)}.");
        Change(ground, chapel, broken ? WGChapelState.Broken : chapel.State, part);
        if (!broken)
            return;

        chapel.Mended = 0f;
        _garrison.Noise(place.Position, BrokenNoise);
        if (chapel.Hung is { Uid: { } hung } bell && TryComp<WGChapelHungComponent>(hung, out var hangs))
        {
            chapel.Fallen = SpawnAtPosition(hangs.Fallen, chapel.Centre);
            Sound(hangs.Falls, chapel.Centre, _transform.ToMapCoordinates(chapel.Centre));
            if (hangs.Falls is { } falls)
                _canon.Repeat(_transform.ToMapCoordinates(chapel.Centre), falls, BrokenNoise);
            bell.Uid = null;
            QueueDel(hung);
        }

        foreach (var (_, mob, outside) in _world.Present())
        {
            _world.Show(mob, Loc.GetString($"wg-cathedral-broken-{chapel.Kind.ToString().ToLowerInvariant()}"), PopupType.Large);
            if (Transform(outside).MapUid == ground.Owner && (_transform.GetWorldPosition(outside) - _transform.ToMapCoordinates(chapel.Centre).Position).Length() < Reach * 1.5f)
                _news.Heard(mob, WGSuspicion.Most, WGSuspicion.BlowReach);
        }
    }

    /// <summary>Takes one tile of a part away, and leaves what there is to see of it.</summary>
    private void Remove(WGChapelPiece piece, EntityUid uid)
    {
        if (CompOrNull<WGChapelPartComponent>(uid)?.Leaves is { } leaves)
            piece.Left = SpawnAttachedTo(leaves, piece.At, rotation: piece.Turn);

        piece.Uid = null;
        QueueDel(uid);
    }

    /// <summary>Plays a sound for everybody near a place, and faintly for everybody else on the world. It comes from no side: a part's is stereo.</summary>
    private void Sound(SoundSpecifier? sound, EntityCoordinates at, MapCoordinates place)
    {
        if (sound == null)
            return;

        _ash.Jump(at, WGAshJump.Falls, HeardNear);
        var (near, far) = (Filter.Empty(), Filter.Empty());
        foreach (var (session, _, outside) in _world.Present())
        {
            var where = _transform.GetMapCoordinates(outside);
            var isNear = where.MapId == place.MapId && (where.Position - place.Position).Length() <= HeardNear;
            (isNear ? near : far).AddPlayer(session);
        }

        _audio.PlayGlobal(sound, near, true, AudioParams.Default.WithVolume(2f));
        _audio.PlayGlobal(sound, far, true, AudioParams.Default.WithVolume(-5f));
    }

    /// <summary>Starts a chapel as the last round left it: half mended if it was broken, turned if it was turned.</summary>
    private void Recall(Entity<WGCathedralLandComponent> ground, WGCathedralChapel chapel)
    {
        if (_memory.Last is not { } last)
            return;

        if (last.Turned.Contains(chapel.Kind) && Places(ground.Comp, chapel.Kind, WGCathedralPostKind.Altar).FirstOrDefault().Entity is { } altar)
            SpawnAtPosition(Reminder, Transform(altar).Coordinates);
        if (!last.Broken.Contains(chapel.Kind) || chapel.Parts.Count == 0)
            return;

        foreach (var part in chapel.Parts)
        {
            part.State = WGPartState.Gone;
            foreach (var piece in part.Pieces)
            {
                if (piece.Uid is { } uid)
                    Remove(piece, uid);
            }
        }

        if (chapel.Hung is { Uid: { } hung } bell && TryComp<WGChapelHungComponent>(hung, out var hangs))
        {
            chapel.Fallen = SpawnAtPosition(hangs.Fallen, chapel.Centre);
            bell.Uid = null;
            QueueDel(hung);
        }

        chapel.Mended = Recalled;
        Change(ground, chapel, WGChapelState.Broken);
        Scaffold(chapel);
        Log.Info($"The {chapel.Kind} was broken last round, and is being mended.");
    }

    /// <summary>Puts the masons' scaffolding up round what is gone from a chapel, or takes it down.</summary>
    private void Scaffold(WGCathedralChapel chapel)
    {
        if (chapel.State != WGChapelState.Broken || chapel.Mended <= 0f)
        {
            foreach (var pole in chapel.Scaffolding)
            {
                QueueDel(pole);
            }

            chapel.Scaffolding.Clear();
            return;
        }

        if (chapel.Scaffolding.Count > 0)
            return;

        foreach (var piece in chapel.Parts.SelectMany(part => part.Pieces))
        {
            chapel.Scaffolding.Add(SpawnAttachedTo(Scaffolding, piece.At));
        }
    }

    /// <summary>Makes every part of a chapel again, and hangs up what fell.</summary>
    private void Restore(Entity<WGCathedralLandComponent> ground, WGCathedralChapel chapel)
    {
        foreach (var part in chapel.Parts)
        {
            if (part.State != WGPartState.Whole)
                Heal(part);
            part.Healed = false;
            foreach (var piece in part.Pieces)
            {
                if (piece.Uid is { } there && !TerminatingOrDeleted(there))
                    continue;

                var uid = SpawnAttachedTo(piece.Proto, piece.At, rotation: piece.Turn);
                piece.Uid = uid;
                QueueDel(piece.Left);
                piece.Left = null;
                var comp = Comp<WGChapelPartComponent>(uid);
                (comp.Kind, comp.Index) = (chapel.Kind, part.Index);
            }
        }

        if (chapel.Hung is { Uid: null } bell)
            bell.Uid = SpawnAttachedTo(bell.Proto, bell.At, rotation: bell.Turn);
        if (chapel.Fallen is { } fallen)
            QueueDel(fallen);

        chapel.Fallen = null;
        chapel.Mended = 0f;
        Scaffold(chapel);
        Change(ground, chapel, chapel.State == WGChapelState.Broken ? WGChapelState.Stands : chapel.State);
    }

    /// <summary>The masons work while the world is under, on the chapels that were broken first.</summary>
    private void Mend(Entity<WGCathedralLandComponent> ground, WGCathedralChapelsComponent chapels, float seconds)
    {
        if (_world.TryGetWorld(out var world) && world.Value.Comp.Phase == WGCathedralPhase.Under)
            Work(ground, chapels, seconds);
    }

    /// <summary>Has the masons work for so many seconds.</summary>
    public void Work(Entity<WGCathedralLandComponent> ground, WGCathedralChapelsComponent chapels, float seconds)
    {
        var broken = chapels.Chapels.Where(chapel => chapel.State == WGChapelState.Broken).OrderBy(chapel => chapel.Broke);
        foreach (var chapel in broken.Take(WGCathedralCrowd.Gangs(_world.InPlay())).ToList())
        {
            chapel.Mended += seconds / Mending;
            Scaffold(chapel);
            if (chapel.Mended >= 1f)
                Restore(ground, chapel);
        }
    }
}
