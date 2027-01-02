using System.Numerics;
using Content.Server.Carrying;
using Content.Server._WG.Noise;
using Content.Server.Cargo.Components;
using Content.Server.NameIdentifier;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.NameIdentifier;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>
/// Perhaps, the lab's cat. Nobody near and nothing loud, and she is in two places. Touch either of her and it turns out
/// she was in one of them all along; an Esper's Resonance says which. A loud noise just puts her back where she was.
/// </summary>
public sealed partial class WGEsperLabCatSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGEsperLabSystem _lab = default!;
    [Dependency] private WGNoiseSystem _noise = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;

    private const string EchoPrototype = "WGEsperLabCatEcho";
    private const string Hearts = "EffectHearts";
    private static readonly SoundSpecifier Meow = new SoundPathSpecifier("/Audio/Animals/cat_meow.ogg");
    private static readonly Color Pale = Color.FromHex("#C8FAFF");

    private static readonly TimeSpan DodgeEvery = TimeSpan.FromSeconds(1);

    private float _accumulator;
    private readonly List<Entity<WGEsperLabCatComponent>> _cats = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEsperLabCatComponent, MapInitEvent>(OnMapInit, after: new[] { typeof(NameIdentifierSystem) });
        SubscribeLocalEvent<WGEsperLabCatComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<WGEsperLabCatComponent, InteractHandEvent>(OnPet, before: new[] { typeof(InteractionPopupSystem) });
        SubscribeLocalEvent<WGEsperLabCatComponent, PullStartedMessage>(OnPulled);
        SubscribeLocalEvent<WGEsperLabCatComponent, EntGotInsertedIntoContainerMessage>(OnBoxed);
        SubscribeLocalEvent<WGEsperLabCatComponent, BeforeDamageChangedEvent>(OnHurt);
    }

    /// <summary>
    /// Both of her go by the one name, with no number to tell them apart. The second place can't be carried off or sold:
    /// it might not be there.
    /// </summary>
    private void OnMapInit(Entity<WGEsperLabCatComponent> ent, ref MapInitEvent args)
    {
        RemComp<NameIdentifierComponent>(ent);
        if (Prototype(ent) is { } prototype)
            _meta.SetEntityName(ent, prototype.Name);
        if (!ent.Comp.Echo)
            return;

        RemComp<CarriableComponent>(ent);
        RemComp<MobPriceComponent>(ent);
    }

    private void OnTerminating(Entity<WGEsperLabCatComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Other is not { } other || !TryComp<WGEsperLabCatComponent>(other, out var comp))
            return;

        comp.Other = null;
        Dirty(other, comp);
        if (comp.Echo)
            QueueDel(other);
    }

    private void OnPet(Entity<WGEsperLabCatComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || ent.Comp.Other == null)
            return;

        args.Handled = true;
        var here = _random.Prob(0.5f);
        var at = Transform(ent).Coordinates;
        if (Settle(ent, here) is not { } cat)
            return;

        if (here)
        {
            SpawnAttachedTo(Hearts, Transform(cat).Coordinates);
            _audio.PlayPvs(Meow, cat);
            _popup.PopupEntity(Loc.GetString("wg-esper-cat-here"), cat, args.User);
        }
        else
        {
            _popup.PopupCoordinates(Loc.GetString("wg-esper-cat-elsewhere"), at, args.User);
        }
    }

    private void OnPulled(Entity<WGEsperLabCatComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid == ent.Owner && ent.Comp.Other != null)
            Settle(ent, !ent.Comp.Echo);
    }

    private void OnBoxed(Entity<WGEsperLabCatComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (ent.Comp.Other != null)
            Settle(ent, !ent.Comp.Echo);
    }

    /// <summary>Nothing can hurt her. Whatever hits her finds that she was somewhere else.</summary>
    private void OnHurt(Entity<WGEsperLabCatComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Cancelled || !args.Damage.AnyPositive())
            return;

        args.Cancelled = true;
        if (_timing.CurTime < ent.Comp.NextDodge)
            return;

        if (ent.Comp.Other is { } other)
        {
            var cat = ent.Comp.Echo ? other : ent.Owner;
            Comp<WGEsperLabCatComponent>(cat).NextDodge = _timing.CurTime + DodgeEvery;
            Settle(ent, false);
            return;
        }

        ent.Comp.NextDodge = _timing.CurTime + DodgeEvery;
        if (Elsewhere(ent) is not { } spot || _container.IsEntityInContainer(ent))
            return;

        _psionics.Shimmer(Transform(ent).Coordinates, Pale, 0.5f, 0.5f);
        _transform.SetCoordinates(ent, spot);
        _psionics.Shimmer(spot, Pale, 0.5f, 0.5f);
    }

    /// <summary>An Esper's Resonance on either of her: she is there.</summary>
    public bool Observe(EntityUid user, EntityUid target)
    {
        if (!TryComp<WGEsperLabCatComponent>(target, out var comp) || comp.Other == null
            || !_examine.InRangeUnOccluded(user, target, WGPerception.Radius))
            return false;

        if (Settle((target, comp), true) is not { } cat)
            return false;

        _popup.PopupEntity(Loc.GetString("wg-esper-cat-observed"), cat, user);
        return true;
    }

    /// <summary>Puts her in a second place near the first, if there is a free tile she could see it from.</summary>
    public bool Split(Entity<WGEsperLabCatComponent> ent)
    {
        if (ent.Comp.Echo || ent.Comp.Other != null || Elsewhere(ent) is not { } at)
            return false;

        var echo = SpawnAttachedTo(EchoPrototype, at);
        var other = EnsureComp<WGEsperLabCatComponent>(echo);
        other.Echo = true;
        other.Other = ent;
        ent.Comp.Other = echo;
        Dirty(echo, other);
        Dirty(ent);
        _psionics.Shimmer(at, Pale, 0.5f, 0.5f);
        return true;
    }

    /// <summary>A free tile within her reach and sight, but not right beside her.</summary>
    private EntityCoordinates? Elsewhere(Entity<WGEsperLabCatComponent> ent)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return null;

        var origin = _map.TileIndicesFor(grid, map, xform.Coordinates);
        for (var i = 0; i < 12; i++)
        {
            var tile = origin + new Vector2i(_random.Next(-ent.Comp.Reach, ent.Comp.Reach + 1), _random.Next(-ent.Comp.Reach, ent.Comp.Reach + 1));
            if ((tile - origin).LengthSquared < 4 || !_map.TryGetTileRef(grid, map, tile, out var turf) || turf.Tile.IsEmpty
                || _turf.IsTileBlocked(turf, CollisionGroup.MobMask))
                continue;

            var at = _map.GridTileToLocal(grid, map, tile);
            if (_examine.InRangeUnOccluded(ent, at, ent.Comp.Reach * 2f))
                return at;
        }

        return null;
    }

    /// <summary>
    /// She turns out to be in one place. <paramref name="here"/> says whether it is this one. Returns her, there.
    /// </summary>
    public EntityUid? Settle(Entity<WGEsperLabCatComponent> ent, bool here)
    {
        if (ent.Comp.Other is not { } other || !TryComp<WGEsperLabCatComponent>(other, out var comp))
            return null;

        var (cat, echo) = ent.Comp.Echo ? (other, ent.Owner) : (ent.Owner, other);
        var stays = here ? ent.Owner : other;
        var left = Transform(stays == ent.Owner ? other : ent.Owner).Coordinates;
        ent.Comp.Other = comp.Other = null;
        ent.Comp.Alone = comp.Alone = 0f;
        if (stays == echo && !_container.IsEntityInContainer(cat))
            _transform.SetCoordinates(cat, _transform.GetMoverCoordinates(echo));

        Dirty(cat, Comp<WGEsperLabCatComponent>(cat));
        QueueDel(echo);
        _psionics.Shimmer(left, Pale, 0.5f, 0.5f);
        return cat;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < 1f)
            return;

        var seconds = _accumulator;
        _accumulator = 0f;
        _cats.Clear();
        var query = EntityQueryEnumerator<WGEsperLabCatComponent>();
        while (query.MoveNext(out var uid, out var cat))
        {
            if (!cat.Echo)
                _cats.Add((uid, cat));
        }

        foreach (var ent in _cats)
        {
            var quiet = _lab.Band(_noise.LoudnessAt(_transform.GetMapCoordinates(ent))) <= 1;
            if (ent.Comp.Other is { } other)
            {
                var apart = _transform.GetWorldPosition(ent) - _transform.GetWorldPosition(other);
                if (!quiet || !_mobs.IsAlive(ent) || Transform(ent).MapID != Transform(other).MapID || apart.Length() > ent.Comp.Furthest)
                    Settle(ent, true);
                continue;
            }

            if (!quiet || !_mobs.IsAlive(ent) || _container.IsEntityInContainer(ent) || HasCompany(ent))
            {
                ent.Comp.Alone = 0f;
                continue;
            }

            ent.Comp.Alone += seconds;
            if (ent.Comp.Alone >= ent.Comp.LonelySeconds && !Split(ent))
                ent.Comp.Alone = 0f;
        }
    }

    /// <summary>Whether a player's body is close enough to be company.</summary>
    private bool HasCompany(Entity<WGEsperLabCatComponent> ent)
    {
        var here = _transform.GetMapCoordinates(ent);
        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID == here.MapId && _mobs.IsAlive(uid) && here.InRange(_transform.GetMapCoordinates(uid), ent.Comp.Company))
                return true;
        }

        return false;
    }
}
