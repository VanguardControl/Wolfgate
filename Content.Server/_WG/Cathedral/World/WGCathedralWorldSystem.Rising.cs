using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Planets;
using Content.Server._WG.Rests;
using Content.Server.GameTicking;
using Content.Shared._FarHorizons.StarSystem;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Planets;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.World;

/// <summary>The Shard's clock: under, tolling, up, sinking. The world never moves; its levels lead out to whichever of its two bodies is current.</summary>
public sealed partial class WGCathedralWorldSystem
{
    /// <summary>Strokes it waits past the last bell for its ground to be ready, before it gives the rising up.</summary>
    private const int LateMost = 4;

    private static readonly TimeSpan Breath = TimeSpan.FromSeconds(WGCathedralBreath.Length);

    /// <summary>However much is given for it, the bells don't begin sooner than this.</summary>
    private static readonly TimeSpan SoonestBegins = TimeSpan.FromMinutes(3);

    private readonly List<MapCoordinates> _centres = new();

    /// <summary>Moves the clock on once its time has come. It counts from the stroke, not from the tick that noticed it.</summary>
    public void Step(Entity<WGCathedralWorldComponent> world, TimeSpan now)
    {
        if (now < world.Comp.Next)
            return;

        var stroke = world.Comp.Next;
        switch (world.Comp.Phase)
        {
            case WGCathedralPhase.Under:
                // Nobody would be left to see it, or it isn't wanted.
                if (!Enabled || _ticker.RunLevel != GameRunLevel.InRound || _roundEnd.IsRoundEndRequested())
                {
                    world.Comp.Next = WGCathedralClock.OnStroke(now + TimeSpan.FromMinutes(1));
                    Moved(world);
                }
                else
                    TryToll(world, stroke);
                break;
            case WGCathedralPhase.Tolling:
                Toll(world, stroke);
                break;
            case WGCathedralPhase.Up:
                world.Comp.Next = world.Comp.Sinks;
                SetPhase(world, WGCathedralPhase.Sinking);
                break;
            case WGCathedralPhase.Sinking:
                Sink(world, stroke);
                break;
        }
    }

    /// <summary>When it next comes up or, while it is up, when it sinks.</summary>
    public TimeSpan Due(WGCathedralWorldComponent world)
    {
        if (world.Phase is WGCathedralPhase.Up or WGCathedralPhase.Sinking)
            return world.Sinks;

        // Its bells are a breath apart, and it is there at the last.
        var bells = _proto.Index(world.Cathedral).Bells;
        return world.Next + Breath * Math.Max(0, world.Phase == WGCathedralPhase.Tolling ? bells - world.Bells - 1 : bells);
    }

    /// <summary>Starts the bells if there is a place for it to rise; otherwise it waits a while.</summary>
    public bool TryToll(Entity<WGCathedralWorldComponent> world, TimeSpan stroke)
    {
        var proto = _proto.Index(world.Comp.Cathedral);
        if (world.Comp.Phase != WGCathedralPhase.Under || Pick(world) is not { } spot)
        {
            Log.Info("There was nowhere for the Shard to rise; it waits.");
            world.Comp.Next = WGCathedralClock.OnStroke(stroke + proto.SkipWait);
            Moved(world);
            return false;
        }

        if (!EnsureGround(world) || Unmade(world))
        {
            Log.Error("The Shard's ground was never finished, so it doesn't rise.");
            world.Comp.Next = WGCathedralClock.OnStroke(stroke + proto.SkipWait);
            Moved(world);
            return false;
        }

        world.Comp.Spot = spot;
        world.Comp.Bells = 0;
        world.Comp.Late = 0;
        // Settled now and not live: what everyone is told is what happens.
        world.Comp.Stay = WGCathedralClock.Stay(proto, Fallen(world.Comp.Sector), _pews.Filled);
        world.Comp.Feast = PickFeast(world);
        world.Comp.Next = stroke + Breath;
        SetPhase(world, WGCathedralPhase.Tolling);
        return true;
    }

    /// <summary>Strikes the next bell. The last one waits for the ground, and brings the world.</summary>
    private void Toll(Entity<WGCathedralWorldComponent> world, TimeSpan stroke)
    {
        // Nobody would be there to see it.
        if (_ticker.RunLevel == GameRunLevel.PostRound || _roundEnd.IsRoundEndRequested())
        {
            StayUnder(world, stroke);
            return;
        }

        var proto = _proto.Index(world.Comp.Cathedral);
        world.Comp.Next = stroke + Breath;
        if (world.Comp.Bells + 1 < proto.Bells)
        {
            Strike(world);
            return;
        }

        if (!GroundReady(world) && world.Comp.Late++ < LateMost)
            return;

        // The sector has moved in the five minutes since the spot was picked.
        if (!GroundReady(world) || (world.Comp.Spot is { } spot && StillClear(world, spot) ? spot : Pick(world)) is not { } at)
        {
            Log.Warning("The Shard could not rise: its ground was not ready, or its place was taken.");
            StayUnder(world, stroke);
            return;
        }

        Strike(world);
        if (Rise(world, at, stroke))
            return;

        Log.Error("The Shard could not rise: there is something wrong with its pocket or its surface.");
        StayUnder(world, stroke);
    }

    /// <summary>The bells were for nothing: it tries again after a while.</summary>
    private void StayUnder(Entity<WGCathedralWorldComponent> world, TimeSpan stroke)
    {
        world.Comp.Spot = null;
        world.Comp.Next = WGCathedralClock.OnStroke(stroke + _proto.Index(world.Comp.Cathedral).SkipWait);
        SetPhase(world, WGCathedralPhase.Under);
    }

    /// <summary>The feast its next rising keeps. It counts as kept once it has risen.</summary>
    private ProtoId<WGCathedralFeastPrototype>? PickFeast(Entity<WGCathedralWorldComponent> world)
    {
        var feasts = _proto.EnumeratePrototypes<WGCathedralFeastPrototype>().ToDictionary(feast => feast.ID, feast => feast.First);
        var next = WGCathedralFeast.Next(feasts, world.Comp.Kept, world.Comp.AskedFor, _random.Next(), world.Comp.Before);
        return next == null ? null : (ProtoId<WGCathedralFeastPrototype>?) next;
    }

    /// <summary>Which feasts were the last to be kept before this round.</summary>
    public void KeptBefore(Entity<WGCathedralWorldComponent> world, List<string> feasts) => world.Comp.Before = feasts;

    /// <summary>Asks for a feast: now if the world is up or about to be, and otherwise for its next rising.</summary>
    public void AskFor(Entity<WGCathedralWorldComponent> world, ProtoId<WGCathedralFeastPrototype>? feast)
    {
        world.Comp.AskedFor = feast;
        if (world.Comp.Phase != WGCathedralPhase.Under)
            world.Comp.Feast = feast;
    }

    /// <summary>
    /// Settles where its next rising is to be, or as near to that as it can, and what it keeps. Only while it is under. Without a place it only
    /// takes back the one that was settled before, and whoever has been told where it rises was told right.
    /// </summary>
    public bool Plan(Entity<WGCathedralWorldComponent> world, Vector2? near, ProtoId<WGCathedralFeastPrototype>? feast)
    {
        if (world.Comp.Phase != WGCathedralPhase.Under)
            return false;

        if (near != null || world.Comp.Planned)
            world.Comp.Chosen = near;
        world.Comp.Planned = near != null;
        world.Comp.AskedFor = feast;
        return true;
    }

    /// <summary>Where it rises next, as near as can be told. Asking settles it, unless the Choir settle on somewhere else.</summary>
    public Vector2? Foretell(Entity<WGCathedralWorldComponent> world)
    {
        return world.Comp.Phase == WGCathedralPhase.Tolling ? world.Comp.Spot : world.Comp.Chosen ??= Pick(world);
    }

    /// <summary>Shortens its wait, though never to less than a few minutes. How much it came to.</summary>
    public TimeSpan Sooner(Entity<WGCathedralWorldComponent> world, TimeSpan by)
    {
        if (world.Comp.Phase != WGCathedralPhase.Under)
            return TimeSpan.Zero;

        var soonest = WGCathedralClock.OnStroke(_timing.CurTime + SoonestBegins);
        var next = WGCathedralClock.OnStroke(world.Comp.Next - by);
        next = next < soonest ? soonest : next;
        if (next >= world.Comp.Next)
            return TimeSpan.Zero;

        var gained = world.Comp.Next - next;
        world.Comp.Next = next;
        Moved(world);
        return gained;
    }

    /// <summary>Has it stay up until this at least, or the stroke after it. What has been announced holds.</summary>
    public bool Stretch(Entity<WGCathedralWorldComponent> world, TimeSpan until)
    {
        // A second for the stroke that falls on it to count.
        var sinks = WGCathedralClock.OnStroke(until - TimeSpan.FromSeconds(1));
        if (world.Comp.Phase != WGCathedralPhase.Up || sinks <= world.Comp.Sinks)
            return false;

        world.Comp.Later += sinks - world.Comp.Sinks;
        world.Comp.Sinks = sinks;
        world.Comp.Next = Warned(world, _timing.CurTime);
        Log.Info($"The Shard sinks at {sinks} now, {world.Comp.Later} later than it was to.");
        Moved(world);
        return true;
    }

    private void Moved(Entity<WGCathedralWorldComponent> world)
    {
        var moved = new WGCathedralMovedEvent(world);
        RaiseLocalEvent(ref moved);
    }

    /// <summary>The sector's worlds by name, but for the Shard itself, and where each is from the sector's middle.</summary>
    public List<(string Name, Vector2 At, Vector2 From)> Worlds(Entity<WGCathedralWorldComponent> world)
    {
        var found = new List<(string, Vector2, Vector2)>();
        if (!TryComp<StarSystemMapComponent>(world.Comp.Sector, out var system) || system.StarSystem is not { } stars)
            return found;

        var (centre, _, _) = Around(world);
        foreach (var planet in stars.Planets)
        {
            if (world.Comp.Spot is not { } spot || (planet.Position - spot).LengthSquared() > 1f)
                found.Add((planet.Name, planet.Position, planet.Position - centre));
        }

        return found;
    }

    private void Strike(Entity<WGCathedralWorldComponent> world)
    {
        var bell = new WGCathedralBellEvent(world, ++world.Comp.Bells);
        RaiseLocalEvent(ref bell);
    }

    /// <summary>Hangs the Shard in the sector: a second body there, which its levels answer to until it sinks.</summary>
    public bool Rise(Entity<WGCathedralWorldComponent> world, Vector2 at, TimeSpan stroke)
    {
        if (world.Comp.SectorBody != null || world.Comp.PocketBody is not { } pocketBody
            || !TryComp<WGSectorPlanetComponent>(pocketBody, out var pocket)
            || !TryComp<WGPlanetNetworkComponent>(world.Comp.Network, out var network)
            || pocket.Surface is not { } surfaceId || !_proto.TryIndex(surfaceId, out var surface))
            return false;

        var sector = (world.Comp.Sector, EnsureComp<StarSystemMapComponent>(world.Comp.Sector));
        var body = _stars.WgAddPlanet(sector, surface.PlanetType, at);
        // Not registered: that would build the world a second time.
        var planet = _planets.ApplySurface(body, surface);
        planet.Comp.Network = pocket.Network;
        planet.Comp.OrbitMap = pocket.OrbitMap;
        Dirty(planet);
        Answer(network, body);
        RemComp<WGUnchartedWorldComponent>(world.Comp.Network.Value);

        world.Comp.SectorBody = body;
        world.Comp.Spot = at;
        (world.Comp.Chosen, world.Comp.Planned) = (null, false);
        world.Comp.Rises++;
        world.Comp.AskedFor = null;
        if (world.Comp.Feast is { } feast)
            world.Comp.Kept.Add(feast);

        world.Comp.Rose = stroke;
        world.Comp.Later = TimeSpan.Zero;
        world.Comp.Sinks = WGCathedralClock.OnStroke(stroke + world.Comp.Stay - TimeSpan.FromSeconds(1));
        world.Comp.Next = Warned(world, stroke);
        Log.Info($"The Shard rose at {at} and sinks at {world.Comp.Sinks}.");
        SetPhase(world, WGCathedralPhase.Up);
        return true;
    }

    /// <summary>Takes the Shard out of the sector, with everyone and everything on it.</summary>
    public void Sink(Entity<WGCathedralWorldComponent> world, TimeSpan stroke)
    {
        if (world.Comp.SectorBody is { } body && !TerminatingOrDeleted(body))
        {
            if (TryComp<WGPlanetNetworkComponent>(world.Comp.Network, out var network) && world.Comp.PocketBody is { } pocketBody)
            {
                Answer(network, pocketBody);
                EnsureComp<WGUnchartedWorldComponent>(world.Comp.Network.Value);
            }

            // A body that goes takes its network with it, and so everyone on the world. This one lets go first.
            if (TryComp<WGSectorPlanetComponent>(body, out var planet))
            {
                planet.Network = null;
                planet.OrbitMap = null;
            }

            _stars.WgRemovePlanet((world.Comp.Sector, EnsureComp<StarSystemMapComponent>(world.Comp.Sector)), body,
                world.Comp.Spot ?? _transform.GetWorldPosition(body));
        }

        world.Comp.SectorBody = null;
        world.Comp.Spot = null;
        var proto = _proto.Index(world.Comp.Cathedral);
        world.Comp.Next = WGCathedralClock.OnStroke(stroke + WGCathedralClock.Wait(proto, Fallen(world.Comp.Sector), world.Comp.Rises));
        Log.Info($"The Shard sank; it tolls again at {world.Comp.Next}.");
        SetPhase(world, WGCathedralPhase.Under);
    }

    /// <summary>Sends it back early, with this long left on it.</summary>
    public bool Hurry(TimeSpan left)
    {
        if (!TryGetWorld(out var world) || world.Value.Comp.Phase is not (WGCathedralPhase.Up or WGCathedralPhase.Sinking))
            return false;

        var sinks = WGCathedralClock.OnStroke(_timing.CurTime + left);
        if (sinks >= world.Value.Comp.Sinks)
            return false;

        world.Value.Comp.Sinks = sinks;
        world.Value.Comp.Next = sinks;
        SetPhase(world.Value, WGCathedralPhase.Sinking);
        return true;
    }

    /// <summary>Turns it on, or off until the server restarts. If its bells are ringing they stop; if it is up it stays until it sinks.</summary>
    public void SetEnabled(bool enabled)
    {
        _config.SetCVar(WGCathedralCVars.Enabled, enabled);
        if (!enabled && TryGetWorld(out var world) && world.Value.Comp.Phase == WGCathedralPhase.Tolling)
            StayUnder(world.Value, _timing.CurTime);
    }

    /// <summary>Has it toll now, for admins: at a place, or wherever it would have been. False unless it is under.</summary>
    public bool TollNow(Vector2? at = null)
    {
        if (!TryGetWorld(out var world) || world.Value.Comp.Phase != WGCathedralPhase.Under)
            return false;

        if (at != null)
            (world.Value.Comp.Chosen, world.Value.Comp.Planned) = (at, false);
        return TryToll(world.Value, WGCathedralClock.OnStroke(_timing.CurTime) - Breath);
    }

    /// <summary>Opens its pocket and makes the world in it, if that hasn't been done. Its ground forms over the next minutes.</summary>
    public bool EnsureGround(Entity<WGCathedralWorldComponent> world)
    {
        if (world.Comp.Network is { } levels && !TerminatingOrDeleted(levels))
            return true;

        var pocket = _rests.EnsurePocket(world.Owner, _proto.Index(world.Comp.Cathedral).Pocket);
        var bodies = EntityQueryEnumerator<WGSectorPlanetComponent, TransformComponent>();
        while (bodies.MoveNext(out var uid, out var planet, out var xform))
        {
            if (xform.MapUid != pocket.Owner)
                continue;

            world.Comp.PocketBody = uid;
            // A ship that came near it may have had it made already.
            if (!TryGetEntity(planet.Network, out var network))
            {
                if (!_networks.TryBuildNetwork((uid, planet), out var built))
                {
                    Log.Error($"{ToPrettyString(uid)} could not be built.");
                    return false;
                }

                network = built;
            }

            world.Comp.Network = network;
            EnsureComp<WGUnchartedWorldComponent>(network.Value);
            var made = new WGCathedralMadeEvent(world);
            RaiseLocalEvent(ref made);
            return true;
        }

        Log.Error($"The pocket {ToPrettyString(pocket)} holds no world with a surface.");
        return false;
    }

    /// <summary>Whether the world's ground, church and crypts all stand.</summary>
    public bool GroundReady(Entity<WGCathedralWorldComponent> world)
    {
        if (!TryComp<WGPlanetNetworkComponent>(world.Comp.Network, out var network) || _preload.IsPreloading(network.GroundMap))
            return false;

        // Never begun: the server grows its worlds as people walk them, so there is nothing to wait for.
        return !TryComp<WGCathedralLandComponent>(network.GroundMap, out var land) || land.Built || !land.Begun;
    }

    /// <summary>Whether something went wrong as its ground was made: it no longer forms, and doesn't all stand.</summary>
    private bool Unmade(Entity<WGCathedralWorldComponent> world)
    {
        return TryComp<WGPlanetNetworkComponent>(world.Comp.Network, out var network) && !_preload.IsPreloading(network.GroundMap) && !GroundReady(world);
    }

    /// <summary>How many of a sector's primary anchors have fallen.</summary>
    public int Fallen(EntityUid sector)
    {
        return CompOrNull<WGLatticeFieldComponent>(sector)?.HexAlive.Count(alive => !alive) ?? 0;
    }

    /// <summary>Points everything that asks which body the world hangs under at this one.</summary>
    private void Answer(WGPlanetNetworkComponent network, EntityUid body)
    {
        network.Planet = body;
        if (!TryComp<WGOrbitLayerComponent>(network.OrbitMap, out var orbit))
            return;

        orbit.Planet = GetNetEntity(body);
        Dirty(network.OrbitMap, orbit);
    }

    /// <summary>When everyone is told it will sink: the last stroke that still leaves them the promised time, or near it.</summary>
    private TimeSpan Warned(Entity<WGCathedralWorldComponent> world, TimeSpan stroke)
    {
        var breaths = Math.Max(1, (int) (_proto.Index(world.Comp.Cathedral).SinkWarning / Breath));
        var warned = world.Comp.Sinks - Breath * breaths;
        return warned > stroke ? warned : stroke + Breath;
    }

    private void SetPhase(Entity<WGCathedralWorldComponent> world, WGCathedralPhase phase)
    {
        var from = world.Comp.Phase;
        world.Comp.Phase = phase;
        var changed = new WGCathedralPhaseEvent(world, from);
        RaiseLocalEvent(ref changed);
    }

    /// <summary>The best spot that is clear of everything now, or null if there is none.</summary>
    private Vector2? Pick(Entity<WGCathedralWorldComponent> world)
    {
        var proto = _proto.Index(world.Comp.Cathedral);
        var (centre, worlds, rifts) = Around(world);
        // Drawn to where the round's dead lie thickest, and to what has been taken from it.
        var spots = WGCathedralPlacement.Spots(proto, centre, worlds, new List<Vector2>(), rifts,
            _rites.DeathPlaces().Concat(_relics.Pulls()).ToList(), new System.Random(_random.Next()), world.Comp.Chosen);
        foreach (var spot in spots)
        {
            if (Open(world, spot))
                return spot;
        }

        return null;
    }

    private bool StillClear(Entity<WGCathedralWorldComponent> world, Vector2 spot)
    {
        var (centre, worlds, rifts) = Around(world);
        return WGCathedralPlacement.Passes(_proto.Index(world.Comp.Cathedral), centre, spot, worlds, new List<Vector2>(), rifts)
            && Open(world, spot);
    }

    /// <summary>Whether a spot is clear of ships, stations and wells, by the same rule encounters go by.</summary>
    private bool Open(Entity<WGCathedralWorldComponent> world, Vector2 spot)
    {
        var proto = _proto.Index(world.Comp.Cathedral);
        return _encounters.IsClearSpace(Transform(world).MapID, spot, proto.FromGrids, proto.FromStations);
    }

    /// <summary>The middle of the Shard's sector, and the worlds and the rifts in it.</summary>
    private (Vector2 Centre, List<Vector2> Worlds, List<Vector2> Rifts) Around(Entity<WGCathedralWorldComponent> world)
    {
        _centres.Clear();
        _lattice.GetCentres(_centres);
        var map = Transform(world).MapID;
        var centre = _centres.FirstOrDefault(c => c.MapId == map).Position;

        var worlds = new List<Vector2>();
        if (TryComp<StarSystemMapComponent>(world.Comp.Sector, out var system) && system.StarSystem is { } stars)
            worlds.AddRange(stars.Planets.Select(planet => planet.Position));

        var bodies = EntityQueryEnumerator<WGSectorPlanetComponent, TransformComponent>();
        while (bodies.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid == world.Comp.Sector)
                worlds.Add(_transform.GetWorldPosition(xform));
        }

        var rifts = new List<Vector2>();
        var open = EntityQueryEnumerator<WGRiftComponent, TransformComponent>();
        while (open.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid == world.Comp.Sector)
                rifts.Add(_transform.GetWorldPosition(xform));
        }

        return (centre, worlds, rifts);
    }
}
