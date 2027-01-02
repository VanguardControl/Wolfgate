using System.Numerics;
using Content.Server._WG.Noise;
using Content.Server.Power.EntitySystems;
using Content.Server.Storage.Components;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared.Examine;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Random;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>
/// Two sealed cradles hold one small specimen in both at once. Opening either decides where it is, at even odds. An
/// Esper's Resonance on a sealed cradle decides it there instead. Noise, a lost supply or too much distance
/// decoheres the pair and the specimen stays where it was put.
/// </summary>
public sealed partial class WGSuperpositionCradleSystem : EntitySystem
{
    [Dependency] private SharedEntityStorageSystem _storage = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private WGNoiseSystem _noise = default!;
    [Dependency] private WGEsperLabSystem _lab = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IRobustRandom _random = default!;

    private const string LargestSpecimen = "Normal";
    private float _accumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSuperpositionCradleComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGSuperpositionCradleComponent, AnchorStateChangedEvent>(OnAnchor);
        SubscribeLocalEvent<WGSuperpositionCradleComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGSuperpositionCradleComponent, StorageAfterCloseEvent>(OnClosed);
        SubscribeLocalEvent<WGSuperpositionCradleComponent, StorageBeforeOpenEvent>(OnOpening);
        SubscribeLocalEvent<WGSuperpositionCradleComponent, PowerChangedEvent>(OnPower);
        SubscribeLocalEvent<WGSuperpositionCradleComponent, ExaminedEvent>(OnExamined);
    }

    private void OnMapInit(Entity<WGSuperpositionCradleComponent> ent, ref MapInitEvent args)
    {
        if (Transform(ent).Anchored)
            TryLink(ent);
    }

    private void OnAnchor(Entity<WGSuperpositionCradleComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (args.Anchored)
            TryLink(ent);
        else
            Unlink(ent);
    }

    private void OnShutdown(Entity<WGSuperpositionCradleComponent> ent, ref ComponentShutdown args)
    {
        Unlink(ent);
    }

    private void OnPower(Entity<WGSuperpositionCradleComponent> ent, ref PowerChangedEvent args)
    {
        if (!args.Powered && ent.Comp.Superposed)
            Decohere(ent);
    }

    /// <summary>Pairs with the nearest free anchored cradle on the same grid, within range.</summary>
    public bool TryLink(Entity<WGSuperpositionCradleComponent> ent)
    {
        if (ent.Comp.Partner != null)
            return true;

        var xform = Transform(ent);
        if (!xform.Anchored || xform.GridUid is not { } grid)
            return false;

        var here = _transform.GetWorldPosition(xform);
        EntityUid? best = null;
        var bestDistance = ent.Comp.Range * ent.Comp.Range;
        var query = EntityQueryEnumerator<WGSuperpositionCradleComponent, TransformComponent>();
        while (query.MoveNext(out var other, out var cradle, out var otherXform))
        {
            if (other == ent.Owner || cradle.Partner != null || !otherXform.Anchored || otherXform.GridUid != grid)
                continue;
            var distance = Vector2.DistanceSquared(here, _transform.GetWorldPosition(otherXform));
            if (distance > bestDistance)
                continue;
            best = other;
            bestDistance = distance;
        }

        if (best is not { } partner)
            return false;

        ent.Comp.Partner = partner;
        Comp<WGSuperpositionCradleComponent>(partner).Partner = ent;
        return true;
    }

    public void Unlink(Entity<WGSuperpositionCradleComponent> ent)
    {
        if (ent.Comp.Superposed)
            Decohere(ent);

        if (ent.Comp.Partner is { } partner && TryComp<WGSuperpositionCradleComponent>(partner, out var other))
        {
            other.Partner = null;
            SetState((partner, other), WGCradleState.Calm);
        }

        ent.Comp.Partner = null;
        SetState(ent, WGCradleState.Calm);
    }

    private void SetState(Entity<WGSuperpositionCradleComponent> ent, WGCradleState state)
    {
        if (!TerminatingOrDeleted(ent))
            _appearance.SetData(ent, WGEsperLabVisuals.Cradle, state);
    }

    private bool Closed(EntityUid uid)
    {
        return TryComp<EntityStorageComponent>(uid, out var storage) && !storage.Open;
    }

    private bool Holding(EntityUid uid, out EntityUid specimen)
    {
        specimen = default;
        if (!TryComp<EntityStorageComponent>(uid, out var storage) || storage.Contents.ContainedEntities.Count != 1)
            return false;
        specimen = storage.Contents.ContainedEntities[0];
        return true;
    }

    private bool Empty(EntityUid uid)
    {
        return TryComp<EntityStorageComponent>(uid, out var storage) && storage.Contents.ContainedEntities.Count == 0;
    }

    /// <summary>Whether the pair could hold a superposition now: both sealed, powered, close and quiet.</summary>
    public bool Coherent(Entity<WGSuperpositionCradleComponent> ent, EntityUid partner)
    {
        if (!Closed(ent) || !Closed(partner) || !_power.IsPowered(ent) || !_power.IsPowered(partner))
            return false;

        var a = _transform.GetMapCoordinates(ent);
        var b = _transform.GetMapCoordinates(partner);
        if (a.MapId != b.MapId || Vector2.DistanceSquared(a.Position, b.Position) > ent.Comp.Range * ent.Comp.Range)
            return false;

        return _lab.Band(_noise.LoudnessAt(a)) <= 1 && _lab.Band(_noise.LoudnessAt(b)) <= 1;
    }

    private void OnClosed(Entity<WGSuperpositionCradleComponent> ent, ref StorageAfterCloseEvent args)
    {
        if (ent.Comp.Superposed)
            return;

        SetState(ent, WGCradleState.Calm);
        if (ent.Comp.Partner is not { } partner || !TryComp<WGSuperpositionCradleComponent>(partner, out var other)
            || other.Superposed || !Coherent(ent, partner))
            return;

        // Exactly one small, lifeless specimen between the two.
        EntityUid origin;
        EntityUid specimen;
        if (Holding(ent, out specimen) && Empty(partner))
            origin = ent;
        else if (Holding(partner, out specimen) && Empty(ent))
            origin = partner;
        else
            return;

        if (HasComp<MobStateComponent>(specimen) || !TryComp<ItemComponent>(specimen, out var item)
            || _items.GetSizePrototype(item.Size).Weight > _items.GetSizePrototype(LargestSpecimen).Weight)
            return;

        ent.Comp.Superposed = other.Superposed = true;
        ent.Comp.Origin = origin == ent.Owner;
        other.Origin = origin == partner;
        SetState(ent, WGCradleState.Superposed);
        SetState((partner, other), WGCradleState.Superposed);
    }

    private void OnOpening(Entity<WGSuperpositionCradleComponent> ent, ref StorageBeforeOpenEvent args)
    {
        if (ent.Comp.Superposed)
            Collapse(ent, _random.Prob(0.5f));
    }

    /// <summary>An Esper's Resonance on a sealed, superposed cradle: the specimen is found there.</summary>
    public bool Observe(EntityUid user, EntityUid target)
    {
        if (!TryComp<WGSuperpositionCradleComponent>(target, out var cradle) || !cradle.Superposed
            || !_examine.InRangeUnOccluded(user, target, WGPerception.Radius))
            return false;

        Collapse((target, cradle), true);
        _popup.PopupEntity(Loc.GetString("wg-esper-cradle-observed"), target, user);
        return true;
    }

    /// <summary>Settles the pair. <paramref name="here"/> says whether the specimen ends in this cradle.</summary>
    public void Collapse(Entity<WGSuperpositionCradleComponent> ent, bool here)
    {
        if (!ent.Comp.Superposed || ent.Comp.Partner is not { } partner
            || !TryComp<WGSuperpositionCradleComponent>(partner, out var other))
        {
            ent.Comp.Superposed = false;
            return;
        }

        ent.Comp.Superposed = other.Superposed = false;
        var origin = ent.Comp.Origin ? ent.Owner : partner;
        var destination = here ? ent.Owner : partner;
        if (origin != destination && Holding(origin, out var specimen))
        {
            _storage.Remove(specimen, origin);
            _storage.Insert(specimen, destination);
        }

        if (here)
        {
            ent.Comp.Here++;
            other.There++;
        }
        else
        {
            ent.Comp.There++;
            other.Here++;
        }

        SetState(ent, here ? WGCradleState.Here : WGCradleState.Void);
        SetState((partner, other), here ? WGCradleState.Void : WGCradleState.Here);
    }

    /// <summary>The superposition falls apart without anyone looking. The specimen is where it was put.</summary>
    public void Decohere(Entity<WGSuperpositionCradleComponent> ent)
    {
        if (!ent.Comp.Superposed)
            return;

        if (ent.Comp.Partner is { } partner && TryComp<WGSuperpositionCradleComponent>(partner, out var other))
        {
            other.Superposed = false;
            SetState((partner, other), WGCradleState.Calm);
            _popup.PopupEntity(Loc.GetString("wg-esper-cradle-decohered"), partner, PopupType.Small);
        }

        ent.Comp.Superposed = false;
        SetState(ent, WGCradleState.Calm);
        if (!TerminatingOrDeleted(ent))
            _popup.PopupEntity(Loc.GetString("wg-esper-cradle-decohered"), ent, PopupType.Small);
    }

    private void OnExamined(Entity<WGSuperpositionCradleComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Partner is not { } partner || TerminatingOrDeleted(partner))
        {
            args.PushMarkup(Loc.GetString("wg-esper-cradle-unpaired"));
            return;
        }

        var tiles = (int) MathF.Round((_transform.GetWorldPosition(ent) - _transform.GetWorldPosition(partner)).Length());
        args.PushMarkup(Loc.GetString("wg-esper-cradle-paired", ("tiles", tiles)));
        if (ent.Comp.Superposed)
            args.PushMarkup(Loc.GetString("wg-esper-cradle-superposed"));
        if (ent.Comp.Here + ent.Comp.There > 0)
            args.PushMarkup(Loc.GetString("wg-esper-cradle-tally", ("here", ent.Comp.Here), ("there", ent.Comp.There)));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < 1f)
            return;
        _accumulator = 0f;

        var query = EntityQueryEnumerator<WGSuperpositionCradleComponent>();
        while (query.MoveNext(out var uid, out var cradle))
        {
            if (cradle.Superposed && cradle.Origin
                && (cradle.Partner is not { } partner || TerminatingOrDeleted(partner) || !Coherent((uid, cradle), partner)))
                Decohere((uid, cradle));
        }
    }
}
