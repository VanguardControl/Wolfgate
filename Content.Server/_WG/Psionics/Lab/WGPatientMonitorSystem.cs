using System.Linq;
using Content.Server._WG.Psionics.Perception;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.SideServer;
using Content.Server.Medical;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Server.Temperature.Components;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Access.Systems;
using Content.Shared.Bed.Sleep;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>A bedside monitor and the one bed it watches.</summary>
[RegisterComponent, Access(typeof(WGPatientMonitorSystem))]
public sealed partial class WGPatientMonitorComponent : Component
{
    /// <summary>How far away its bed may stand, in tiles.</summary>
    [DataField]
    public float Reach = 6f;

    /// <summary>How long a patient has to lie sealed in before the bed says anything about their mind.</summary>
    [DataField]
    public TimeSpan Settle = TimeSpan.FromSeconds(6);

    /// <summary>The isolation chamber it is linked to.</summary>
    [DataField]
    public EntityUid? Bed;

    /// <summary>It has had a bed. From then on it only takes another when somebody tells it to.</summary>
    [DataField]
    public bool Placed;

    /// <summary>Whoever the current session is about, and when it began. Null while nothing can be read.</summary>
    public EntityUid? Subject;

    public TimeSpan Since;

    public int Session;

    /// <summary>This session's error on each axis, from -1 to 1.</summary>
    public readonly float[] Stray = new float[WGPatientReading.Axes];

    public TimeSpan NextState;

    /// <summary>When somebody can be talked through their paths again.</summary>
    public TimeSpan NextGuide;
}

/// <summary>
/// The patient monitor. It watches one chamber: Wolfmed's own vital signs for whoever is strapped in, and, once they have
/// lain sealed in a powered bed, a vague reading across the seven disciplines. The reading says nothing certain: somebody
/// ordinary and an Esper the bed can't make out both read flat.
/// </summary>
public sealed partial class WGPatientMonitorSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private HealthAnalyzerSystem _analyzer = default!;
    [Dependency] private WGMeditationChamberSystem _chambers = default!;
    [Dependency] private WGFieldPerceptionSystem _fields = default!;
    [Dependency] private WGPsionicShrineSystem _shrines = default!;
    [Dependency] private WGCoherencySystem _coherency = default!;
    [Dependency] private WGSideServerManager _side = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    /// <summary>How often the link and the patient are looked at. A swap can't be quicker than the canopy.</summary>
    private static readonly TimeSpan Glance = TimeSpan.FromSeconds(0.25);

    private static readonly TimeSpan Refresh = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan GuideRest = TimeSpan.FromSeconds(10);

    /// <summary>How clear a lean is in somebody awake and not Being Still, and in somebody burnt out.</summary>
    private const float Restless = 0.7f;

    private const float Burnt = 0.4f;

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPatientMonitorComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGPatientMonitorComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<WGPatientMonitorComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<WGPatientMonitorComponent, WGPatientCanopyMessage>(OnCanopy);
        SubscribeLocalEvent<WGPatientMonitorComponent, WGPatientLinkMessage>(OnLink);
        SubscribeLocalEvent<WGPatientMonitorComponent, WGPatientGuideMessage>(OnGuide);
        SubscribeLocalEvent<WGPsionEasedEvent>(OnEased);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Glance;
        var query = EntityQueryEnumerator<WGPatientMonitorComponent>();
        while (query.MoveNext(out var uid, out var monitor))
        {
            Watch((uid, monitor));
        }
    }

    /// <summary>Checks the link and the patient, and starts a new session when either is no longer the same.</summary>
    public void Watch(Entity<WGPatientMonitorComponent> ent)
    {
        var monitor = ent.Comp;
        if (monitor.Bed is { } bed && !InReach(ent, bed))
            monitor.Bed = null;

        if (monitor.Bed == null && !monitor.Placed)
            LinkNext(ent);

        var session = monitor.Session;
        if (Readable(ent) is var subject && subject != monitor.Subject)
        {
            monitor.Subject = subject;
            monitor.Since = _timing.CurTime;
            monitor.Session++;
            for (var i = 0; i < monitor.Stray.Length; i++)
            {
                monitor.Stray[i] = _random.NextFloat(-1f, 1f);
            }
        }

        var screen = !_power.IsPowered(ent.Owner) ? WGPatientMonitorScreen.Dark
            : Patient(ent) != null ? WGPatientMonitorScreen.Live
            : WGPatientMonitorScreen.Idle;
        _appearance.SetData(ent, WGPatientMonitorVisuals.Screen, screen);

        if (!_ui.IsUiOpen(ent.Owner, WGPatientMonitorUiKey.Key)
            || session == monitor.Session && _timing.CurTime < monitor.NextState)
            return;

        Send(ent);
    }

    /// <summary>The bed it watches, with whatever lies in it.</summary>
    private Entity<WGMeditationChamberComponent>? Bed(Entity<WGPatientMonitorComponent> ent)
    {
        return ent.Comp.Bed is { } bed && TryComp<WGMeditationChamberComponent>(bed, out var chamber) ? (bed, chamber) : null;
    }

    private EntityUid? Patient(Entity<WGPatientMonitorComponent> ent)
    {
        return Bed(ent) is { } bed ? _chambers.Occupant(bed) : null;
    }

    /// <summary>Whoever the bed can listen to right now: alive, sealed in, in a whole and powered bed, with the monitor on.</summary>
    private EntityUid? Readable(Entity<WGPatientMonitorComponent> ent)
    {
        return _power.IsPowered(ent.Owner) && Bed(ent) is { } bed && bed.Comp.Closed && Shielded(bed)
               && _chambers.Occupant(bed) is { } patient && !_mobs.IsDead(patient)
            ? patient
            : null;
    }

    /// <summary>Whether a bed's shell is whole and powered.</summary>
    private bool Shielded(Entity<WGMeditationChamberComponent> bed)
    {
        return _fields.Whole(bed) && _fields.Silencing(bed);
    }

    private bool InReach(Entity<WGPatientMonitorComponent> ent, EntityUid bed)
    {
        return !TerminatingOrDeleted(bed) && HasComp<WGMeditationChamberComponent>(bed)
               && Transform(bed).GridUid is { } grid && Transform(ent).GridUid == grid
               && _transform.InRange(ent.Owner, bed, ent.Comp.Reach);
    }

    /// <summary>
    /// Takes the nearest bed no other monitor watches, or the next one out if it already has one. False when there is
    /// none, which leaves the link as it was.
    /// </summary>
    public bool LinkNext(Entity<WGPatientMonitorComponent> ent)
    {
        var taken = new HashSet<EntityUid>();
        var others = EntityQueryEnumerator<WGPatientMonitorComponent>();
        while (others.MoveNext(out var uid, out var other))
        {
            if (uid != ent.Owner && other.Bed is { } theirs && InReach((uid, other), theirs))
                taken.Add(theirs);
        }

        var free = new List<(EntityUid Bed, float Far)>();
        var here = _transform.GetWorldPosition(ent);
        var beds = EntityQueryEnumerator<WGMeditationChamberComponent>();
        while (beds.MoveNext(out var uid, out _))
        {
            if (!taken.Contains(uid) && InReach(ent, uid))
                free.Add((uid, (_transform.GetWorldPosition(uid) - here).LengthSquared()));
        }

        if (free.Count == 0)
            return false;

        var order = free.OrderBy(bed => bed.Far).ThenBy(bed => bed.Bed.Id).Select(bed => bed.Bed).ToList();
        var next = ent.Comp.Bed is { } now ? order[(order.IndexOf(now) + 1) % order.Count] : order[0];
        ent.Comp.Placed = true;
        ent.Comp.Bed = next;
        return true;
    }

    /// <summary>Everything the monitor tells whoever reads it.</summary>
    public WGPatientMonitorState Read(Entity<WGPatientMonitorComponent> ent)
    {
        var state = new WGPatientMonitorState { Session = ent.Comp.Session };
        if (Bed(ent) is not { } bed)
            return state;

        state.Linked = true;
        (state.Steps, state.Way) = Bearing(ent, bed);
        state.Closed = bed.Comp.Closed;
        state.Shielded = Shielded(bed);
        if (_chambers.Occupant(bed) is not { } patient)
            return state;

        state.Patient = Identity.Name(patient, EntityManager);
        state.Vitals = _analyzer.BuildVitals(patient);
        if (TryComp<TemperatureComponent>(patient, out var warmth) && float.IsFinite(warmth.CurrentTemperature))
            state.Temperature = warmth.CurrentTemperature;

        if (ent.Comp.Subject != patient)
            return state;

        state.Scan = WGPatientScan.Settling;
        if (_timing.CurTime - ent.Comp.Since < ent.Comp.Settle)
            return state;

        state.Scan = WGPatientScan.Read;
        state.Reading = Reading(patient, ent.Comp.Stray);
        return state;
    }

    /// <summary>The seven coarse values. This is the only thing that leaves here about what somebody is.</summary>
    private byte[] Reading(EntityUid patient, float[] stray)
    {
        if (!TryComp<WGPsionComponent>(patient, out var psion) || psion.Interference >= WGEsperInterferenceLevel.Suppress)
            return WGPatientReading.Shape(null, 0, null, 0, 0f, stray);

        var clarity = psion.BurnoutRemaining > 0f ? Burnt
            : psion.Still || HasComp<SleepingComponent>(patient) || _mobs.IsIncapacitated(patient) ? 1f
            : Restless;
        return WGPatientReading.Shape(Axis(psion.Primary), psion.PrimaryDepth, Axis(psion.Secondary), psion.SecondaryDepth, clarity, stray);
    }

    private int? Axis(ProtoId<WGPsionicDisciplinePrototype>? discipline)
    {
        return discipline is { } id && _prototypes.TryIndex(id, out var proto) ? proto.Order - 1 : null;
    }

    private (int Steps, Direction Way) Bearing(EntityUid monitor, EntityUid bed)
    {
        var away = Transform(bed).LocalPosition - Transform(monitor).LocalPosition;
        return ((int) MathF.Round(away.Length()), away.LengthSquared() < 0.01f ? Direction.Invalid : away.GetDir());
    }

    private void Send(Entity<WGPatientMonitorComponent> ent)
    {
        ent.Comp.NextState = _timing.CurTime + Refresh;
        _ui.SetUiState(ent.Owner, WGPatientMonitorUiKey.Key, Read(ent));
    }

    private void OnOpened(Entity<WGPatientMonitorComponent> ent, ref BoundUIOpenedEvent args)
    {
        Watch(ent);
        Send(ent);
    }

    /// <summary>The button by the bed is a hand on the canopy: the same rules, and it works without the bed's power.</summary>
    private void OnCanopy(Entity<WGPatientMonitorComponent> ent, ref WGPatientCanopyMessage args)
    {
        if (!_power.IsPowered(ent.Owner) || Bed(ent) is not { } bed || !InReach(ent, bed))
            return;

        if (args.Closed && _chambers.HandsOn(bed))
            _popup.PopupEntity(Loc.GetString("wg-esper-chamber-hands"), ent, args.Actor);
        else
            _chambers.SetCanopy(bed, args.Closed, null);

        Watch(ent);
        Send(ent);
    }

    private void OnLink(Entity<WGPatientMonitorComponent> ent, ref WGPatientLinkMessage args)
    {
        Relink(ent, args.Actor);
        Send(ent);
    }

    /// <summary>The Handler's half of choosing a path or letting one go. It takes the monitor's access, and they hear the same whoever is in the bed.</summary>
    private void OnGuide(Entity<WGPatientMonitorComponent> ent, ref WGPatientGuideMessage args)
    {
        if (!_power.IsPowered(ent.Owner) || Bed(ent) is not { } bed || !InReach(ent, bed) || !bed.Comp.Closed
            || _chambers.Occupant(bed) is not { } patient || patient == args.Actor || _timing.CurTime < ent.Comp.NextGuide)
            return;

        if (!_access.IsAllowed(args.Actor, ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-esper-control-not-cleared"), ent, args.Actor, PopupType.SmallCaution);
            return;
        }

        if (_side.IsSide)
        {
            _popup.PopupEntity(Loc.GetString("wg-side-only-main"), ent, args.Actor, PopupType.SmallCaution);
            return;
        }

        ent.Comp.NextGuide = _timing.CurTime + GuideRest;
        if (_shrines.OfferGuided(patient, args.Actor))
            _coherency.Care(args.Actor, patient);

        _popup.PopupEntity(Loc.GetString("wg-patient-guided"), ent, args.Actor);
    }

    /// <summary>A hurt has let go in the bed, with somebody watching over it at the monitor.</summary>
    private void OnEased(ref WGPsionEasedEvent args)
    {
        var query = EntityQueryEnumerator<WGPatientMonitorComponent>();
        while (query.MoveNext(out var uid, out var monitor))
        {
            if (monitor.Subject != args.Psion)
                continue;

            foreach (var actor in _ui.GetActors(uid, WGPatientMonitorUiKey.Key))
            {
                _coherency.Care(actor, args.Psion);
            }
        }
    }

    private void Relink(Entity<WGPatientMonitorComponent> ent, EntityUid user)
    {
        var before = ent.Comp.Bed;
        if (!LinkNext(ent))
            _popup.PopupEntity(Loc.GetString("wg-patient-no-bed"), ent, user);
        else if (ent.Comp.Bed == before)
            _popup.PopupEntity(Loc.GetString("wg-patient-same-bed"), ent, user);
        else
            _popup.PopupEntity(Where(ent), ent, user);

        Watch(ent);
    }

    private void OnVerbs(Entity<WGPatientMonitorComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-patient-link"),
            Act = () => Relink(ent, user),
        });
    }

    private string Where(Entity<WGPatientMonitorComponent> ent)
    {
        if (Bed(ent) is not { } bed)
            return Loc.GetString("wg-patient-unlinked");

        var (steps, way) = Bearing(ent, bed);
        return Loc.GetString("wg-patient-linked", ("steps", steps), ("way", Loc.GetString($"wg-patient-way-{way.ToString().ToLowerInvariant()}")));
    }

    private void OnExamined(Entity<WGPatientMonitorComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Where(ent));
    }
}
