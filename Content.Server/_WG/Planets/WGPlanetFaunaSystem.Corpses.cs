using Content.Shared._WG.CCVar;
using Content.Shared.Item;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Events;
using Robust.Shared.Configuration;
using Robust.Shared.Map;

namespace Content.Server._WG.Planets;

/// <summary>
/// Deletes the corpses of wild animals nobody came back for. A dead animal leaves the living count, so another takes its
/// place, and each corpse is some thirty entities with its organs and solutions.
/// </summary>
public sealed partial class WGPlanetFaunaSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>Metres from the nearest observer within which a corpse stays, as for a living animal.</summary>
    private const float CorpseRange = 96f;

    /// <summary>Most corpses deleted in one pass, five seconds apart.</summary>
    private const int CorpsesPerPass = 4;

    /// <summary>Ticks after a corpse was spawned in which what it came with was spawned too.</summary>
    private const uint BornWithSlack = 1;

    /// <summary>Dead wild animals and the ground each was born on.</summary>
    private readonly Dictionary<EntityUid, EntityUid> _corpses = new();
    private readonly List<EntityUid> _corpsesGone = new();
    private float _corpseRetire;

    private void InitializeCorpses()
    {
        Subs.CVar(_cfg, PlanetCVars.CorpseRetire, value => _corpseRetire = value, true);
        SubscribeLocalEvent<WGPlanetWildlifeComponent, PullStartedMessage>(OnPulled);
    }

    private void OnPulled(Entity<WGPlanetWildlifeComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid == ent.Owner)
            ent.Comp.Taken = true;
    }

    /// <summary>Starts watching an animal that died; one that was deleted is nothing to watch.</summary>
    private void NoteCorpse(EntityUid uid, EntityUid ground)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<WGPlanetWildlifeComponent>(uid, out var wildlife))
            return;

        wildlife.LastNearby = _timing.CurTime;
        _corpses[uid] = ground;
    }

    /// <summary>Deletes, a few a pass, the corpses nobody has been near for long enough and nobody has touched.</summary>
    private void RetireCorpses(IReadOnlyList<EntityCoordinates> observers)
    {
        _corpsesGone.Clear();
        var retired = 0;

        foreach (var (uid, ground) in _corpses)
        {
            // Gone, brought back to life, or somebody's: no longer watched.
            if (TerminatingOrDeleted(uid)
                || TerminatingOrDeleted(ground)
                || !TryComp<WGPlanetWildlifeComponent>(uid, out var wildlife)
                || wildlife.Taken
                || !TryComp<MobStateComponent>(uid, out var state)
                || state.CurrentState != MobState.Dead)
            {
                _corpsesGone.Add(uid);
                continue;
            }

            var xform = Transform(uid);
            if (xform.ParentUid != ground || _corpseRetire <= 0f || NearObserver(xform.Coordinates, observers, CorpseRange))
            {
                wildlife.LastNearby = _timing.CurTime;
                continue;
            }

            if (retired >= CorpsesPerPass || (_timing.CurTime - wildlife.LastNearby).TotalSeconds < _corpseRetire)
                continue;

            _corpsesGone.Add(uid);
            if (HoldsForeign(uid, MetaData(uid).CreationTick.Value))
                continue;

            Log.Info($"Deleting the corpse {ToPrettyString(uid)} at {xform.Coordinates}: nobody near for {_corpseRetire:0} s.");
            QueueDel(uid);
            retired++;
        }

        foreach (var uid in _corpsesGone)
        {
            _corpses.Remove(uid);
        }
    }

    /// <summary>Whether anything in or on an entity is an item it was not spawned with, or has a mind.</summary>
    private bool HoldsForeign(EntityUid uid, uint born)
    {
        if (TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind)
            return true;

        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            var made = MetaData(child).CreationTick.Value;
            if (HasComp<ItemComponent>(child) && (made < born || made > born + BornWithSlack))
                return true;

            if (HoldsForeign(child, born))
                return true;
        }

        return false;
    }
}
