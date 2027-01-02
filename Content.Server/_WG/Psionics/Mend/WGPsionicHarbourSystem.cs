using System.Linq;
using Content.Server._WG.Psionics.Focus;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Wolfmed.Life;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Mend;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Mend;

/// <summary>
/// Harbour: while a psion holds it open nobody of flesh and blood dies near them and nothing hurts them, whoever's side they
/// are on. Their wounds stay as they are and the brain's clock stands still. When it closes the pain comes back all at once,
/// and whoever should be dead by then is.
/// </summary>
public sealed partial class WGPsionicHarbourSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PainSystem _pain = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicFocusSystem _focus = default!;
    [Dependency] private WolfmedLifeSystem _life = default!;

    public static readonly ProtoId<WGPsionicPowerPrototype> Power = "WGPsionicHarbour";

    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(0.25);

    /// <summary>What Harbour goes by among everything else that dulls a body's pain, and more than any body can feel.</summary>
    private const string ReliefId = "WGPsionicHarbour";
    private const float Relief = 5000f;

    private readonly HashSet<Entity<MobStateComponent>> _inside = new();
    private readonly List<Entity<WGPsionicHarbouredComponent>> _gone = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicFocusEndedEvent>(OnFocusEnded);
        SubscribeLocalEvent<WGPsionicHarbourComponent, ComponentShutdown>(OnClosed);
        SubscribeLocalEvent<WGPsionicHarbouredComponent, UpdateMobStateEvent>(OnUpdateMobState, after: new[] { typeof(MobThresholdSystem) });
        SubscribeLocalEvent<WGPsionicHarbouredComponent, ComponentShutdown>(OnReleased);
    }

    /// <summary>Opens a Harbour round a psion. They have to stand still in it, unhurt, and hold nothing else.</summary>
    public void Open(EntityUid psion, float radius, TimeSpan time, Color colour)
    {
        _focus.Begin(psion, Power, null, time, needsSight: false, needsStill: true);
        var now = _timing.CurTime;
        var harbour = EnsureComp<WGPsionicHarbourComponent>(psion);
        harbour.Radius = radius;
        harbour.Colour = colour;
        harbour.Since = now;
        harbour.Until = now + time;
        harbour.NextCheck = now + CheckEvery;
        Dirty(psion, harbour);
        Sweep((psion, harbour));
    }

    private void OnFocusEnded(ref WGPsionicFocusEndedEvent args)
    {
        if (args.Power == Power)
            RemComp<WGPsionicHarbourComponent>(args.Psion);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (Count<WGPsionicHarbourComponent>() == 0 && Count<WGPsionicHarbouredComponent>() == 0)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGPsionicHarbourComponent>();
        while (query.MoveNext(out var uid, out var harbour))
        {
            if (now < harbour.NextCheck)
                continue;

            harbour.NextCheck = now + CheckEvery;
            Sweep((uid, harbour));
        }

        // Whoever was out of play as it closed, in a cryo pod or a file, would never die again.
        _gone.Clear();
        var taken = EntityQueryEnumerator<WGPsionicHarbouredComponent>();
        while (taken.MoveNext(out var uid, out var harboured))
        {
            if (!harboured.Psions.Any(psion => HasComp<WGPsionicHarbourComponent>(psion)))
                _gone.Add((uid, harboured));
        }

        foreach (var body in _gone)
        {
            RemComp<WGPsionicHarbouredComponent>(body);
        }
    }

    /// <summary>Takes in whoever has come near, and lets go of whoever has left.</summary>
    private void Sweep(Entity<WGPsionicHarbourComponent> ent)
    {
        _inside.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.Radius, _inside, LookupFlags.All);
        foreach (var body in _inside)
        {
            if (body.Owner != ent.Owner)
                TakeIn(ent, body);
        }

        _gone.Clear();
        var query = EntityQueryEnumerator<WGPsionicHarbouredComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out var harboured, out var state))
        {
            if (harboured.Psions.Contains(ent) && !_inside.Contains((uid, state)))
                _gone.Add((uid, harboured));
        }

        foreach (var body in _gone)
        {
            LetGo(body, ent);
        }
    }

    private void TakeIn(Entity<WGPsionicHarbourComponent> ent, Entity<MobStateComponent> body)
    {
        if (!TryComp<WGPsionicHarbouredComponent>(body, out var harboured))
        {
            if (_bodies.IsDead(body) || _bodies.IsSynthetic(body) || !_mobState.SetCanDie(body.AsNullable(), false))
                return;

            harboured = AddComp<WGPsionicHarbouredComponent>(body);
            harboured.HadBrain = _life.HasBrain(body);
        }

        harboured.Psions.Add(ent);

        // It fades by itself, so it is topped up long before any of the pain shows through.
        if (TryComp<PainComponent>(body, out var pain)
            && (!pain.SuppressionModifiers.TryGetValue(ReliefId, out var held) || held.Amount < Relief / 2f))
            _pain.WgHoldRelief((body, pain), ReliefId, Relief);

        if (ent.Comp.Told.Add(body))
            _popup.PopupEntity(Loc.GetString("wg-psionics-harbour-felt"), body, body, PopupType.Medium);
    }

    private void LetGo(Entity<WGPsionicHarbouredComponent> body, EntityUid psion)
    {
        if (body.Comp.Psions.Remove(psion) && body.Comp.Psions.Count == 0)
            RemComp<WGPsionicHarbouredComponent>(body);
    }

    private void OnClosed(Entity<WGPsionicHarbourComponent> ent, ref ComponentShutdown args)
    {
        _gone.Clear();
        var query = EntityQueryEnumerator<WGPsionicHarbouredComponent>();
        while (query.MoveNext(out var uid, out var harboured))
        {
            if (harboured.Psions.Contains(ent))
                _gone.Add((uid, harboured));
        }

        foreach (var body in _gone)
        {
            LetGo(body, ent);
        }
    }

    /// <summary>Damage that would have killed them leaves them at death's door.</summary>
    private void OnUpdateMobState(Entity<WGPsionicHarbouredComponent> ent, ref UpdateMobStateEvent args)
    {
        if (args.State == MobState.Dead && ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.State = _mobState.HasState(ent, MobState.Critical, args.Component) ? MobState.Critical : args.Component.CurrentState;
    }

    /// <summary>Gives a body its death back, and the death itself if it was owed one.</summary>
    private void OnReleased(Entity<WGPsionicHarbouredComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _pain.WgHoldRelief(ent.Owner, ReliefId, FixedPoint2.Zero);
        if (!_mobState.SetCanDie(ent.Owner, true))
            return;

        if (!_life.OwnsDeath(ent))
            _mobState.UpdateMobState(ent);
        else if (_life.IsBrainDead(ent) || ent.Comp.HadBrain && !_life.HasBrain(ent))
            _life.Kill(ent);
    }
}
