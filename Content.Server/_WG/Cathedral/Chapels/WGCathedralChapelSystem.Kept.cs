using Content.Server._WG.Cathedral.Rooms;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.Chapels;

/// <summary>On the dead who lie on a bier of the Charnel House while it works for the visitors.</summary>
[RegisterComponent, Access(typeof(WGCathedralChapelSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGKeptDeadComponent : Component;

/// <summary>The turned Charnel House: a body on a bier doesn't rot or get up, and a visitor's is left at Lantern Post when the world sinks.</summary>
public sealed partial class WGCathedralChapelSystem
{
    /// <summary>Tiles from the middle of a bier at which somebody lies on it.</summary>
    private const float OnBier = 0.8f;

    /// <summary>Tiles from the middle of the chapel to its furthest bier.</summary>
    private const float BiersWithin = 14f;

    private const string LanternPost = "ASF Lantern Post";

    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private WGTornDoorwaySystem _doorway = default!;

    private readonly HashSet<Entity<MobStateComponent>> _onBier = new();
    private readonly HashSet<EntityUid> _keptDead = new();
    private TimeSpan _nextKept;

    private void InitializeKept()
    {
        SubscribeLocalEvent<WGKeptDeadComponent, IsRottingEvent>((Entity<WGKeptDeadComponent> _, ref IsRottingEvent args) => args.Handled = true);
    }

    private void UpdateKept(TimeSpan now)
    {
        if (now < _nextKept)
            return;

        _nextKept = now + TimeSpan.FromSeconds(1);
        _keptDead.Clear();
        if (TryGet(WGCathedralChapelKind.CharnelHouse, out _, out var chapel) && chapel.State == WGChapelState.Turned)
        {
            foreach (var part in chapel.Parts)
            {
                foreach (var piece in part.Pieces)
                {
                    if (!TerminatingOrDeleted(piece.Uid))
                        Lying(piece.At);
                }
            }

            var biers = EntityQueryEnumerator<WGCathedralBierComponent, TransformComponent>();
            while (biers.MoveNext(out _, out _, out var xform))
            {
                if (_transform.InRange(xform.Coordinates, chapel.Centre, BiersWithin))
                    Lying(xform.Coordinates);
            }
        }

        var kept = EntityQueryEnumerator<WGKeptDeadComponent>();
        while (kept.MoveNext(out var uid, out _))
        {
            if (!_keptDead.Remove(uid))
                RemCompDeferred<WGKeptDeadComponent>(uid);
        }

        foreach (var body in _keptDead)
        {
            AddComp<WGKeptDeadComponent>(body);
        }
    }

    /// <summary>Notes the dead who lie on a bier.</summary>
    private void Lying(EntityCoordinates bier)
    {
        _onBier.Clear();
        _lookup.GetEntitiesInRange(bier, OnBier, _onBier);
        foreach (var body in _onBier)
        {
            if (_mobs.IsDead(body, body))
                _keptDead.Add(body);
        }
    }

    /// <summary>The world has gone under. Whoever isn't one of its own is left where somebody will find them.</summary>
    private void SendKept()
    {
        var bodies = new List<EntityUid>();
        var kept = EntityQueryEnumerator<WGKeptDeadComponent>();
        while (kept.MoveNext(out var uid, out _))
        {
            if (!_world.Belongs(uid))
                bodies.Add(uid);
        }

        foreach (var body in bodies)
        {
            if (_doorway.Leave(body, LanternPost))
                Log.Info($"{ToPrettyString(body)} was left at Lantern Post by the turned Charnel House.");
        }
    }
}
