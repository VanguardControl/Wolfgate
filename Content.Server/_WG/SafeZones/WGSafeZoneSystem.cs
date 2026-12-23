using System.Linq;
using System.Numerics;
using Content.Server._Mono.FireControl;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.ShipPa;
using Content.Server._WG.ShipShields;
using Content.Server._WG.Tether;
using Content.Server._WG.TractorBeam;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Server.Physics.Controllers;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Shared._Mono.FireControl;
using Content.Shared._WG.SafeZones;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Popups;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Hitscan.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Controllers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.SafeZones;

/// <summary>What a ship did in a safe zone.</summary>
public enum WGSafeZoneOffence : byte
{
    /// <summary>Fired a ship gun inside the zone.</summary>
    Fired,

    /// <summary>Hit the station.</summary>
    HitStation,

    /// <summary>Hit a ship inside the zone.</summary>
    HitShip,
}

/// <summary>
/// A station's safe zone. A ship that fires in it is hailed and told to stop; if it fires again after the grace, the
/// station's beam carries it out. Shots are counted from the ship guns' own shot and hit events, and nothing runs per
/// tick while no ship is warned or held.
/// </summary>
public sealed partial class WGSafeZoneSystem : VirtualController
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ShipPaSystem _pa = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    /// <summary>The least damage of a hit that counts: a mining laser's pulse does less.</summary>
    private const float MinimumHit = 5f;

    /// <summary>A ship is judged at most this often for firing, and as often for hitting something.</summary>
    private static readonly TimeSpan JudgeInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.5);

    private static readonly SoundSpecifier HailSound = new SoundPathSpecifier("/Audio/_WG/Hailing/hail_ring.ogg");
    private static readonly Color HailColor = Color.FromHex("#ffbf40");

    private readonly List<Entity<WGSafeZoneComponent>> _zones = new();
    private readonly Dictionary<EntityUid, Offender> _offenders = new();
    private readonly Dictionary<EntityUid, TimeSpan> _judgedFire = new();
    private readonly Dictionary<EntityUid, TimeSpan> _judgedHits = new();
    private readonly List<EntityUid> _checking = new();
    private TimeSpan _nextCheck;
    private bool _enabled;

    /// <summary>A ship a station has warned.</summary>
    private sealed class Offender
    {
        /// <summary>The station that warned it.</summary>
        public EntityUid Zone;

        /// <summary>When it last fired or hit something it shouldn't have.</summary>
        public TimeSpan Last;

        /// <summary>From when on its fire is answered with the beam: the end of its grace, or of its rest once let go.</summary>
        public TimeSpan TakeFrom;

        /// <summary>When it may next be hailed for firing on.</summary>
        public TimeSpan NextHail;

        /// <summary>It fired past its grace; the beam takes it at the next check.</summary>
        public bool Due;

        public Hold? Hold;
    }

    public override void Initialize()
    {
        // Last of all that moves a ship, so nothing else has a say in where a held one goes.
        UpdatesAfter.Add(typeof(MoverController));
        UpdatesAfter.Add(typeof(TractorBeamSystem));
        UpdatesAfter.Add(typeof(TractorBeamStationKeepingSystem));
        UpdatesAfter.Add(typeof(RopeSystem));
        base.Initialize();

        Subs.CVar(_config, SafeZoneCVars.Enabled, value => _enabled = value, true);

        SubscribeLocalEvent<WGSafeZoneComponent, ComponentStartup>(OnZoneStartup);
        SubscribeLocalEvent<WGSafeZoneComponent, ComponentShutdown>(OnZoneShutdown);
        SubscribeLocalEvent<WGCrewHullHitEvent>(OnHullHit);
        SubscribeLocalEvent<WGShipShieldAttackedEvent>(OnShieldHit);
        SubscribeLocalEvent<HitscanAmmoComponent, HitscanRaycastFiredEvent>(OnBeamHit, after: [typeof(HitscanReflectSystem)]);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
    }

    /// <summary>Whether a station has warned a ship and still remembers it.</summary>
    public bool IsWarned(EntityUid ship) => _offenders.ContainsKey(ship);

    /// <summary>Whether a station's beam has a ship.</summary>
    public bool IsHeld(EntityUid ship) => _offenders.TryGetValue(ship, out var offender) && offender.Hold != null;

    private void OnZoneStartup(Entity<WGSafeZoneComponent> zone, ref ComponentStartup args)
    {
        _zones.Add(zone);
    }

    private void OnZoneShutdown(Entity<WGSafeZoneComponent> zone, ref ComponentShutdown args)
    {
        _zones.RemoveAll(other => other.Owner == zone.Owner);
    }

    private void OnRestart(RoundRestartCleanupEvent args)
    {
        _offenders.Clear();
        _held.Clear();
        _judgedFire.Clear();
        _judgedHits.Clear();
        _nextCheck = TimeSpan.Zero;
    }

    /// <summary>
    /// A ship gun fired. Called for every shot of every ship, so all it does for one outside the zones is compare
    /// distances.
    /// </summary>
    public void GunFired(EntityUid gun, EntityUid grid)
    {
        if (_zones.Count == 0 || !_enabled)
            return;

        var xform = Transform(gun);
        if (FindZone(xform.MapUid, TransformSystem.GetWorldPosition(xform)) is not { } zone || zone.Owner == grid)
            return;

        var now = _timing.CurTime;
        if (now < _judgedFire.GetValueOrDefault(grid) || IsTool(gun))
            return;

        Mark(_judgedFire, grid, now);
        Judge(zone, grid, WGSafeZoneOffence.Fired);
    }

    private void OnHullHit(ref WGCrewHullHitEvent args)
    {
        if (args.Damage >= MinimumHit)
            ShipHit(args.Grid, args.AttackerGrid);
    }

    private void OnShieldHit(ref WGShipShieldAttackedEvent args)
    {
        if (_zones.Count > 0 && args.Damage >= MinimumHit && args.Weapon is { } weapon && HasComp<FireControllableComponent>(weapon))
            ShipHit(args.Grid, args.AttackerGrid);
    }

    /// <summary>A ship's beam on the station itself: a part that can't be damaged reports no hit of its own.</summary>
    private void OnBeamHit(Entity<HitscanAmmoComponent> beam, ref HitscanRaycastFiredEvent args)
    {
        if (_zones.Count == 0 || args.Canceled || args.HitEntities is not { Count: > 0 } hits
            || !HasComp<FireControllableComponent>(args.Gun) || IsTool(args.Gun) || Transform(args.Gun).GridUid is not { } attacker)
            return;

        foreach (var hit in hits)
        {
            if (!TryComp(hit, out TransformComponent? xform) || xform.GridUid is not { } struck || !HasComp<WGSafeZoneComponent>(struck))
                continue;

            ShipHit(struck, attacker);
            return;
        }
    }

    /// <summary>A ship's weapon hit a grid. It counts if that is a station with a safe zone or a ship inside one.</summary>
    private void ShipHit(EntityUid struck, EntityUid attacker)
    {
        if (_zones.Count == 0 || !_enabled || struck == attacker || _timing.CurTime < _judgedHits.GetValueOrDefault(attacker))
            return;

        Entity<WGSafeZoneComponent> zone;
        var offence = WGSafeZoneOffence.HitStation;
        if (TryComp<WGSafeZoneComponent>(struck, out var station))
        {
            zone = (struck, station);
        }
        else
        {
            if (FindZone(Transform(struck).MapUid, Centre(struck)) is not { } around || !IsShip(struck) || IsRaider(struck))
                return;

            zone = around;
            offence = WGSafeZoneOffence.HitShip;
        }

        // A mech in open space can be the attacker too, and a station answers for its own guns.
        if (!HasComp<MapGridComponent>(attacker) || HasComp<WGSafeZoneComponent>(attacker))
            return;

        Mark(_judgedHits, attacker, _timing.CurTime);
        Judge(zone, attacker, offence);
    }

    private static void Mark(Dictionary<EntityUid, TimeSpan> judged, EntityUid ship, TimeSpan now)
    {
        if (judged.Count > 128)
            judged.Clear();

        judged[ship] = now + JudgeInterval;
    }

    /// <summary>The safe zone a point lies in, if any.</summary>
    private Entity<WGSafeZoneComponent>? FindZone(EntityUid? map, Vector2 at)
    {
        foreach (var zone in _zones)
        {
            if (Transform(zone).MapUid == map && Vector2.DistanceSquared(Centre(zone), at) <= zone.Comp.Radius * zone.Comp.Radius)
                return zone;
        }

        return null;
    }

    /// <summary>The middle of a grid, on its map.</summary>
    private Vector2 Centre(EntityUid grid)
    {
        return TryComp<MapGridComponent>(grid, out var comp)
            ? Vector2.Transform(comp.LocalAABB.Center, TransformSystem.GetWorldMatrix(grid))
            : TransformSystem.GetWorldPosition(grid);
    }

    /// <summary>Warns a ship for its first offence, and marks it for the beam if it goes on once its grace is over.</summary>
    private void Judge(Entity<WGSafeZoneComponent> zone, EntityUid ship, WGSafeZoneOffence offence)
    {
        var known = _offenders.GetValueOrDefault(ship);
        if (known?.Hold != null)
            return;

        var now = _timing.CurTime;
        if (IsRaider(ship))
        {
            zone.Comp.RaidUntil = now + zone.Comp.RaidPause;
            return;
        }

        if (StandsAside(zone) || IsExempt(ship) || offence == WGSafeZoneOffence.Fired && UnderMissiles(ship))
            return;

        if (known == null || known.Zone != zone.Owner)
        {
            _offenders[ship] = new Offender
            {
                Zone = zone,
                Last = now,
                TakeFrom = now + zone.Comp.Grace,
                NextHail = now + zone.Comp.HailInterval,
            };
            SetLabel(ship, false);
            Warn(zone, ship, offence);
            return;
        }

        known.Last = now;
        if (now < known.TakeFrom)
            return;

        if (CanCarry(zone, ship, _group))
        {
            // Taken at the next check, not in the middle of a shot or a collision.
            known.Due = true;
            _nextCheck = TimeSpan.Zero;
        }
        else if (now >= known.NextHail)
        {
            known.NextHail = now + zone.Comp.HailInterval;
            Warn(zone, ship, offence);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (_offenders.Count == 0 || now < _nextCheck)
            return;

        _nextCheck = now + CheckInterval;
        _checking.Clear();
        _checking.AddRange(_offenders.Keys);
        foreach (var ship in _checking)
        {
            Check(ship, _offenders[ship], now);
        }
    }

    /// <summary>Takes a ship that is due, steers one that is held and forgets one that has behaved for long enough.</summary>
    private void Check(EntityUid ship, Offender offender, TimeSpan now)
    {
        if (TerminatingOrDeleted(ship) || TerminatingOrDeleted(offender.Zone) || !_enabled
            || !TryComp<WGSafeZoneComponent>(offender.Zone, out var comp))
        {
            Drop(ship, offender);
            Forget(ship);
            return;
        }

        Entity<WGSafeZoneComponent> zone = (offender.Zone, comp);
        if (offender.Hold != null)
        {
            Steer(zone, ship, offender, now);
            return;
        }

        if (offender.Due)
        {
            offender.Due = false;
            if (!StandsAside(zone) && CanCarry(zone, ship, _group))
                Take(zone, ship, offender, now);
            return;
        }

        if (now >= offender.TakeFrom && now >= offender.Last + comp.Memory)
            Forget(ship);
    }

    private void Forget(EntityUid ship)
    {
        _offenders.Remove(ship);
        if (!TerminatingOrDeleted(ship))
            RemComp<WGSafeZoneWarnedComponent>(ship);
    }

    private void SetLabel(EntityUid ship, bool held)
    {
        var label = EnsureComp<WGSafeZoneWarnedComponent>(ship);
        if (label.Held == held)
            return;

        label.Held = held;
        Dirty(ship, label);
    }

    /// <summary>Hails a ship over what it did, with what comes next if the beam can take it.</summary>
    private void Warn(Entity<WGSafeZoneComponent> zone, EntityUid ship, WGSafeZoneOffence offence)
    {
        var station = Name(zone);
        var deed = Loc.GetString(offence switch
        {
            WGSafeZoneOffence.HitStation => "wg-safe-zone-deed-station",
            WGSafeZoneOffence.HitShip => "wg-safe-zone-deed-ship",
            _ => "wg-safe-zone-deed-fired",
        }, ("station", station));
        var next = CanCarry(zone, ship, _group)
            ? Loc.GetString("wg-safe-zone-next-beam", ("seconds", (int) zone.Comp.Grace.TotalSeconds))
            : Loc.GetString("wg-safe-zone-next-stop");

        Hail(zone, ship, Loc.GetString("wg-safe-zone-warning", ("ship", _pa.GetShipName(ship)), ("deed", deed), ("next", next)),
            Loc.GetString("wg-safe-zone-warning-popup", ("station", station)));
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(zone):station} warned {ToPrettyString(ship):ship} in its safe zone ({offence}). At its guns: {Gunners(ship)}");
    }

    /// <summary>Speaks to a ship over its PA, or straight to everyone aboard if it has no speaker, and flags it at its helms and gunnery consoles.</summary>
    private void Hail(EntityUid station, EntityUid ship, string message, string popup)
    {
        if (!_pa.Announce(ship, message, HailSound, Name(station), HailColor))
        {
            var aboard = Filter.Empty().AddInGrid(ship);
            _audio.PlayGlobal(HailSound, aboard, true);
            _chat.DispatchFilteredAnnouncement(aboard, message, ship, Name(station), playSound: false, colorOverride: HailColor);
        }

        var helms = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (helms.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == ship && _power.IsPowered(uid))
                _popup.PopupEntity(popup, uid, PopupType.LargeCaution);
        }

        var guns = EntityQueryEnumerator<FireControlConsoleComponent, TransformComponent>();
        while (guns.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == ship && _power.IsPowered(uid))
                _popup.PopupEntity(popup, uid, PopupType.LargeCaution);
        }
    }

    /// <summary>Who has a gunnery console of a ship open, for the admin log.</summary>
    private string Gunners(EntityUid ship)
    {
        var names = new List<string>();
        var consoles = EntityQueryEnumerator<FireControlConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid != ship)
                continue;

            foreach (var actor in _ui.GetActors(uid, FireControlConsoleUiKey.Key))
            {
                names.Add(ToPrettyString(actor).ToString());
            }
        }

        return names.Count == 0 ? "nobody" : string.Join(", ", names.Distinct());
    }
}
