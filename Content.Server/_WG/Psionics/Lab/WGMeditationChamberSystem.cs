using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Systems;
using Content.Server._WG.Psionics.Perception;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Atmos;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Physics;
using Content.Shared.Power;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>
/// The server's half of the chamber: who is sealed in, the air they breathe, the dock light, and Kiki's rule that nothing
/// is cast through the lining.
/// </summary>
public sealed partial class WGMeditationChamberSystem : SharedWGMeditationChamberSystem
{
    [Dependency] private AtmosphereSystem _air = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private WGFieldPerceptionSystem _fields = default!;

    private const int StepIn =
        (int) (CollisionGroup.MidImpassable | CollisionGroup.HighImpassable | CollisionGroup.LowImpassable);

    /// <summary>What a powered dock feeds the bed. Rebuilt whenever it is read, which also clears what was breathed out.</summary>
    private readonly GasMixture _fed = new(200f);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMeditationChamberComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGMeditationChamberComponent, WGChamberChangedEvent>(OnChanged);
        SubscribeLocalEvent<WGMeditationChamberComponent, PowerChangedEvent>(OnPower);
        SubscribeLocalEvent<WGMeditationChamberComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGMeditationChamberComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGChamberOccupantComponent, ComponentShutdown>(OnReleased);
        SubscribeLocalEvent<WGChamberOccupantComponent, InhaleLocationEvent>(OnInhale);
        SubscribeLocalEvent<WGChamberOccupantComponent, ExhaleLocationEvent>(OnExhale);
        SubscribeLocalEvent<WGChamberOccupantComponent, AtmosExposedGetAirEvent>(OnExposed);
        SubscribeLocalEvent<WGPsionicCastAttemptEvent>(OnCastAttempt);
    }

    private void OnMapInit(Entity<WGMeditationChamberComponent> ent, ref MapInitEvent args)
    {
        Solid(ent);
        Appearance.SetData(ent, WGChamberVisuals.Closed, ent.Comp.Closed);
        Light(ent);
    }

    /// <summary>Marks whoever is now sealed in, frees whoever no longer is, and trades air with the room.</summary>
    private void OnChanged(Entity<WGMeditationChamberComponent> ent, ref WGChamberChangedEvent args)
    {
        var occupant = Occupant(ent);
        var held = EntityQueryEnumerator<WGChamberOccupantComponent>();
        while (held.MoveNext(out var uid, out var mark))
        {
            if (mark.Chamber == ent.Owner && (uid != occupant || !ent.Comp.Closed))
                RemComp(uid, mark);
        }

        if (ent.Comp.Closed && occupant is { } body && !HasComp<WGChamberOccupantComponent>(body))
        {
            Seal(ent, body);
            _physics.SetCanCollide(body, false);
        }

        Solid(ent);
        if (_air.GetTileMixture(ent.Owner, true) is { } room)
        {
            if (!ent.Comp.Closed)
            {
                _air.Merge(room, ent.Comp.Air);
                ent.Comp.Air.Clear();
            }
            else if (ent.Comp.Air.TotalMoles <= 0f)
            {
                _air.Merge(ent.Comp.Air, room.RemoveVolume(ent.Comp.Air.Volume));
            }
        }

        Light(ent);
    }

    /// <summary>With the canopy up people can step into the bed and out of it, like an open locker.</summary>
    private void Solid(Entity<WGMeditationChamberComponent> ent)
    {
        if (!TryComp<FixturesComponent>(ent, out var fixtures))
            return;

        foreach (var (id, fixture) in fixtures.Fixtures)
        {
            var stepped = fixture.CollisionLayer & StepIn;
            if (!ent.Comp.Closed && stepped != 0)
            {
                ent.Comp.Lowered = stepped;
                _physics.SetCollisionLayer(ent, id, fixture, fixture.CollisionLayer & ~StepIn, fixtures);
            }
            else if (ent.Comp.Closed && ent.Comp.Lowered != 0)
            {
                _physics.SetCollisionLayer(ent, id, fixture, fixture.CollisionLayer | ent.Comp.Lowered, fixtures);
            }
        }
    }

    private void OnReleased(Entity<WGChamberOccupantComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _physics.SetCanCollide(ent, true);
    }

    private void OnPower(Entity<WGMeditationChamberComponent> ent, ref PowerChangedEvent args)
    {
        Light(ent);
    }

    /// <summary>The canopy light shows the shell isolating: closed and powered. It is the same for anyone inside.</summary>
    private void Light(Entity<WGMeditationChamberComponent> ent)
    {
        Appearance.SetData(ent, WGEsperLabVisuals.Active, ent.Comp.Closed && _fields.Silencing(ent));
    }

    private void OnExamined(Entity<WGMeditationChamberComponent> ent, ref ExaminedEvent args)
    {
        var canopy = ent.Comp.Closed ? "closed" : "open";
        args.PushMarkup(Occupant(ent) is { } body
            ? Loc.GetString($"wg-esper-chamber-{canopy}-held", ("name", Identity.Name(body, EntityManager)))
            : Loc.GetString($"wg-esper-chamber-{canopy}-empty"));
        args.PushMarkup(Loc.GetString(_fields.Silencing(ent) ? "wg-esper-chamber-powered" : "wg-esper-chamber-unpowered"));
        if (!_fields.Whole(ent))
            args.PushMarkup(Loc.GetString("wg-esper-chamber-cracked"));
    }

    /// <summary>
    /// The air under a closed canopy: the dock's with power, otherwise the room's while it is fit to breathe, otherwise
    /// what the canopy closed on. Null leaves the occupant on the room's air.
    /// </summary>
    private GasMixture? Breath(Entity<WGChamberOccupantComponent> ent)
    {
        if (SealedIn(ent) is not { } chamber || !_fields.Whole(chamber))
            return null;

        if (_fields.Silencing(chamber))
        {
            var moles = Atmospherics.OneAtmosphere * _fed.Volume / (Atmospherics.R * Atmospherics.T20C);
            _fed.Clear();
            _fed.Temperature = Atmospherics.T20C;
            _fed.SetMoles(Gas.Oxygen, moles * Atmospherics.OxygenStandard);
            _fed.SetMoles(Gas.Nitrogen, moles * Atmospherics.NitrogenStandard);
            return _fed;
        }

        return _air.GetTileMixture(chamber.Owner, true) is { } room && Fit(room) ? null : chamber.Comp.Air;
    }

    /// <summary>Whether a room's air is something to breathe: near normal pressure and warmth, enough oxygen, little else.</summary>
    private static bool Fit(GasMixture room)
    {
        var moles = room.TotalMoles;
        return room.Pressure is > Atmospherics.WarningLowPressure and < Atmospherics.WarningHighPressure
               && room.Temperature is > Atmospherics.T0C - 10f and < Atmospherics.T0C + 45f
               && room.GetMoles(Gas.Oxygen) >= moles * 0.17f
               && room.GetMoles(Gas.Oxygen) + room.GetMoles(Gas.Nitrogen) >= moles * 0.97f;
    }

    // Their own tank comes first, whichever handler runs first.
    private void OnInhale(Entity<WGChamberOccupantComponent> ent, ref InhaleLocationEvent args)
    {
        args.Gas ??= Breath(ent);
    }

    private void OnExhale(Entity<WGChamberOccupantComponent> ent, ref ExhaleLocationEvent args)
    {
        args.Gas ??= Breath(ent);
    }

    private void OnExposed(Entity<WGChamberOccupantComponent> ent, ref AtmosExposedGetAirEvent args)
    {
        if (args.Handled || Breath(ent) is not { } air)
            return;

        args.Gas = air;
        args.Handled = true;
    }

    /// <summary>
    /// Kiki's rule: nothing is cast from inside a closed chamber, and nothing reaches in either. The lining takes it.
    /// Going still is what it is for.
    /// </summary>
    private void OnCastAttempt(ref WGPsionicCastAttemptEvent args)
    {
        if (args.Cancelled || args.Power.ID == WGEsperInterferenceSystem.BeStill.Id)
            return;

        if (SealedIn(args.Psion) != null
            || args.Target is { } target && target != args.Psion && SealedIn(target) != null)
            args.Cancel("wg-esper-chamber-refuse");
    }

    /// <summary>However a chamber goes, nobody stays marked as sealed in it.</summary>
    private void OnShutdown(Entity<WGMeditationChamberComponent> ent, ref ComponentShutdown args)
    {
        var held = EntityQueryEnumerator<WGChamberOccupantComponent>();
        while (held.MoveNext(out var uid, out var mark))
        {
            if (mark.Chamber == ent.Owner)
                RemCompDeferred(uid, mark);
        }
    }
}
