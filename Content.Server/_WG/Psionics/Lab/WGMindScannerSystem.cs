using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.Psionics.Progression;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Disk;
using Content.Shared._WG.JobCards;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle.Components;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>
/// Records a seated Esper's baseline. One full session of stillness prints a research disk sized by how many Holds
/// they can carry. Interrupting the session, standing up or losing power starts it again. An Esper by themselves waits a
/// few minutes between records. A Handler at the chair can start another much sooner, and each of those burns.
/// </summary>
public sealed partial class WGMindScannerSystem : EntitySystem
{
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGJobCardSystem _cards = default!;
    [Dependency] private WGCoherencySystem _coherency = default!;
    [Dependency] private WGEsperLabControlSystem _control = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;

    /// <summary>How near the chair somebody has to stay to have seen a session through.</summary>
    private const float AttendRange = 3f;

    private float _accumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMindScannerComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGMindScannerComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
    }

    private void OnExamined(Entity<WGMindScannerComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(_power.IsPowered(ent) ? "wg-esper-scanner-ready" : "wg-esper-scanner-unpowered"));
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(Loc.GetString("wg-esper-scanner-rest",
            ("minutes", Minutes(Rest)), ("seconds", (int) MathF.Ceiling(_cfg.GetCVar(WGPsionicsCVars.ScanAgain)))));
    }

    /// <summary>The same for whoever is in the chair, so it gives nobody away.</summary>
    private void OnVerbs(Entity<WGMindScannerComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || ent.Comp.Subject is not { } subject || subject == args.User)
            return;

        var user = args.User;
        var handler = _cards.HasCard(user, ent.Comp.Attendant);
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-esper-scanner-verb-again"),
            Message = Loc.GetString(handler ? "wg-esper-scanner-verb-again-message" : "wg-esper-scanner-handler-only"),
            Disabled = !handler,
            Act = () => Again(ent, user),
        });
    }

    /// <summary>How long an Esper by themselves waits after a record.</summary>
    private TimeSpan Rest => TimeSpan.FromSeconds(Math.Max(0f, _cfg.GetCVar(WGPsionicsCVars.ScanRest)));

    private static int Minutes(TimeSpan time)
    {
        return Math.Max(1, (int) Math.Ceiling(time.TotalMinutes));
    }

    /// <summary>A Handler starts another session before the Esper in the chair has rested. False if it can't be done yet.</summary>
    public bool Again(Entity<WGMindScannerComponent> ent, EntityUid user)
    {
        if (ent.Comp.Subject is not { } subject || subject == user || !_power.IsPowered(ent))
            return false;

        if (!_cards.HasCard(user, ent.Comp.Attendant))
            return Refuse(ent, user, Loc.GetString("wg-esper-scanner-handler-only"));

        var now = _timing.CurTime;
        if (!TryComp<WGMindScannedComponent>(subject, out var record) || record.Last is not { } last || now >= last + Rest)
            return Refuse(ent, user, Loc.GetString("wg-esper-scanner-warm"));

        var wait = last + TimeSpan.FromSeconds(Math.Max(0f, _cfg.GetCVar(WGPsionicsCVars.ScanAgain))) - now;
        if (wait > TimeSpan.Zero)
            return Refuse(ent, user, Loc.GetString("wg-esper-scanner-cooling", ("seconds", (int) Math.Ceiling(wait.TotalSeconds))));

        if (TryComp<WGPsionComponent>(subject, out var psion) && (psion.Strain >= WGPsionComponent.MaxStrain || psion.BurnoutRemaining > 0f))
            return Refuse(ent, user, Loc.GetString("wg-esper-scanner-enough"));

        if (ent.Comp.Again)
            return true;

        ent.Comp.Again = true;
        _popup.PopupEntity(Loc.GetString("wg-esper-scanner-again-handler"), ent, user);
        _popup.PopupEntity(Loc.GetString("wg-esper-scanner-again"), subject, subject, PopupType.MediumCaution);
        return true;
    }

    private bool Refuse(EntityUid uid, EntityUid user, string words)
    {
        _popup.PopupEntity(words, uid, user, PopupType.SmallCaution);
        return false;
    }

    /// <summary>Points one record is worth for an Esper of this depth.</summary>
    public static int Points(WGMindScannerComponent scanner, int primaryDepth)
    {
        return scanner.BasePoints + scanner.PointsPerHold * WGPsionicHolds.Capacity(primaryDepth);
    }

    /// <summary>The one person who saw a session through: whoever is awake and nearest the chair.</summary>
    private EntityUid? Attending(EntityUid subject)
    {
        EntityUid? nearest = null;
        var best = float.MaxValue;
        var here = _transform.GetMapCoordinates(subject);
        foreach (var person in _lookup.GetEntitiesInRange<WGPsionicCharacterComponent>(here, AttendRange))
        {
            if (person.Owner == subject || !_blocker.CanConsciouslyPerformAction(person))
                continue;

            var far = (_transform.GetMapCoordinates(person).Position - here.Position).LengthSquared();
            if (far >= best)
                continue;

            best = far;
            nearest = person;
        }

        return nearest;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < 1f)
            return;
        var seconds = _accumulator;
        _accumulator = 0f;

        var enabled = _cfg.GetCVar(WGPsionicsCVars.Enabled);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGMindScannerComponent, StrapComponent>();
        while (query.MoveNext(out var uid, out var scanner, out var strap))
        {
            var powered = _power.IsPowered(uid);
            EntityUid? seated = null;
            foreach (var buckled in strap.BuckledEntities)
            {
                seated = buckled;
                break;
            }

            _appearance.SetData(uid, WGEsperLabVisuals.Active, powered && seated != null);

            if (seated != scanner.Subject)
            {
                scanner.Subject = seated;
                scanner.Progress = 0f;
                scanner.Warned = false;
                scanner.Again = false;
                if (seated is { } fresh && powered)
                    _popup.PopupEntity(Loc.GetString("wg-esper-scanner-seated"), fresh, fresh);
            }

            if (!enabled || !powered || seated is not { } subject
                || !TryComp<WGPsionComponent>(subject, out var psion) || !psion.Still)
            {
                if (scanner.Progress > 0f && seated is { } left)
                    _popup.PopupEntity(Loc.GetString("wg-esper-scanner-interrupted"), left, left, PopupType.SmallCaution);
                scanner.Progress = 0f;
                continue;
            }

            var record = EnsureComp<WGMindScannedComponent>(subject);
            if (record.Last + Rest is { } next && now < next && !scanner.Again)
            {
                if (!scanner.Warned)
                {
                    scanner.Warned = true;
                    _popup.PopupEntity(Loc.GetString("wg-esper-scanner-recent", ("minutes", Minutes(next - now))), subject, subject);
                }
                continue;
            }

            // The halo keeps them at work, so nothing eases under it.
            psion.RestSeconds = 0f;
            scanner.Progress += seconds;
            if (scanner.Progress < scanner.Session)
                continue;

            scanner.Progress = 0f;
            scanner.Warned = false;
            record.Last = now;
            if (scanner.Again)
                _psionics.Burn((subject, psion), 1);
            scanner.Again = false;
            var disk = SpawnAttachedTo(scanner.Record, Transform(uid).Coordinates);
            if (TryComp<ResearchDiskComponent>(disk, out var points))
                points.Points = (int) MathF.Round(Points(scanner, psion.PrimaryDepth) * _coherency.Near(subject));
            if (Attending(subject) is { } attending)
                _coherency.Care(attending, subject);
            _control.RecordReading(uid, subject);
            _popup.PopupEntity(Loc.GetString("wg-esper-scanner-done"), subject, subject);
        }
    }
}
