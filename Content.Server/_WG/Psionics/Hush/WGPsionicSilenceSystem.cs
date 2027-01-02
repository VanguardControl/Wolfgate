using System.Numerics;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Noise;
using Content.Server.Radio;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Hush;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Hush;

/// <summary>
/// Silences standing in the world: Stillwater's bubble and Dead Air. Everyone inside one loses their voice and their
/// hearing, no radio works there, a psion inside draws as if sunk, and every shot fired inside a bubble cracks it.
/// </summary>
public sealed partial class WGPsionicSilenceSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WGPsionicHushSystem _hush = default!;
    [Dependency] private WGNoiseSystem _noise = default!;
    [Dependency] private LanguageSystem _language = default!;

    /// <summary>How often a silence looks for who stands in it.</summary>
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(0.25);

    /// <summary>How long someone stays silenced after a silence last found them.</summary>
    private static readonly TimeSpan Linger = TimeSpan.FromSeconds(0.6);

    /// <summary>How far the rush carries as a silence lifts, in radii.</summary>
    private const float RushReach = 1.5f;

    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicSilencedComponent, ComponentShutdown>(OnSilencedShutdown);
        SubscribeLocalEvent<WGPsionicListenEvent>(OnListen);
        SubscribeLocalEvent<WGNoiseEvent>(OnNoise);
        SubscribeLocalEvent<SpeakAttemptEvent>(OnSpeakAttempt);
        SubscribeLocalEvent<RadioSendAttemptEvent>(OnRadioSend);
        SubscribeLocalEvent<RadioReceiveAttemptEvent>(OnRadioReceive);
    }

    /// <summary>Raises a silence at a place. It stays on the hull it was raised on.</summary>
    public Entity<WGPsionicSilenceComponent>? Raise(EntProtoId field, MapCoordinates at, TimeSpan time, EntityUid? psion, Color colour)
    {
        if (at.MapId == MapId.Nullspace || time <= TimeSpan.Zero)
            return null;

        return Begin(Spawn(field, at), time, psion, colour);
    }

    /// <summary>Raises a silence round someone. It goes where they go.</summary>
    public Entity<WGPsionicSilenceComponent>? RaiseAround(EntProtoId field, EntityUid around, TimeSpan time, EntityUid? psion, Color colour)
    {
        if (time <= TimeSpan.Zero || TerminatingOrDeleted(around))
            return null;

        return Begin(SpawnAttachedTo(field, new EntityCoordinates(around, Vector2.Zero)), time, psion, colour);
    }

    private Entity<WGPsionicSilenceComponent> Begin(EntityUid uid, TimeSpan time, EntityUid? psion, Color colour)
    {
        var now = _timing.CurTime;
        var silence = EnsureComp<WGPsionicSilenceComponent>(uid);
        silence.Until = now + time;
        silence.Seconds = (float) time.TotalSeconds;
        silence.Colour = colour;
        silence.Psion = psion;
        silence.NextCheck = now + CheckEvery;
        Dirty(uid, silence);
        Sweep((uid, silence), now);
        return (uid, silence);
    }

    /// <summary>Whether a place is inside a silence.</summary>
    public bool InSilence(MapCoordinates at)
    {
        return TryGetSilence(at, out _);
    }

    /// <summary>Whether someone or something is inside a silence.</summary>
    public bool InSilence(EntityUid uid)
    {
        return TryGetSilence(uid, out _);
    }

    public bool TryGetSilence(EntityUid uid, out Entity<WGPsionicSilenceComponent> field)
    {
        field = default;
        return Count<WGPsionicSilenceComponent>() != 0
            && TryGetSilence(_transform.GetMapCoordinates(uid), out field);
    }

    /// <summary>The silence a place is inside, if any: a total one before a bubble.</summary>
    public bool TryGetSilence(MapCoordinates at, out Entity<WGPsionicSilenceComponent> field)
    {
        field = default;
        if (at.MapId == MapId.Nullspace || Count<WGPsionicSilenceComponent>() == 0)
            return false;

        var found = false;
        var query = EntityQueryEnumerator<WGPsionicSilenceComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var silence, out var xform))
        {
            if (!Within((uid, silence), xform, at))
                continue;

            field = (uid, silence);
            found = true;
            if (silence.Total)
                return true;
        }

        return found;
    }

    /// <summary>Whether a place is inside this silence.</summary>
    public bool Within(Entity<WGPsionicSilenceComponent> field, MapCoordinates at)
    {
        return Within(field, Transform(field), at);
    }

    private bool Within(Entity<WGPsionicSilenceComponent> field, TransformComponent xform, MapCoordinates at)
    {
        if (xform.MapID != at.MapId || EntityManager.IsQueuedForDeletion(field))
            return false;

        var radius = field.Comp.Radius;
        return (_transform.GetWorldPosition(xform) - at.Position).LengthSquared() <= radius * radius;
    }

    /// <summary>One more crack in a bubble. Enough of them shatter it.</summary>
    public void Crack(Entity<WGPsionicSilenceComponent> field, int cracks = 1)
    {
        var silence = field.Comp;
        if (silence.MaxCracks <= 0 || cracks <= 0 || EntityManager.IsQueuedForDeletion(field))
            return;

        silence.Cracks = Math.Min(silence.MaxCracks, silence.Cracks + cracks);
        if (silence.Cracks >= silence.MaxCracks)
            End(field, true);
        else
            Dirty(field);
    }

    /// <summary>Ends a silence now: lifted, or shattered.</summary>
    public void End(Entity<WGPsionicSilenceComponent> field, bool shattered)
    {
        if (TerminatingOrDeleted(field) || EntityManager.IsQueuedForDeletion(field))
            return;

        var silence = field.Comp;
        var at = _transform.GetMapCoordinates(field);
        QueueDel(field);

        var line = shattered ? silence.Shattered : silence.Lifted;
        if (line is { } id)
        {
            var text = Loc.GetString(id);
            foreach (var uid in silence.Inside)
            {
                if (Exists(uid) && Within(at, silence.Radius, _transform.GetMapCoordinates(uid)))
                    _popup.PopupEntity(text, uid, uid, shattered ? PopupType.MediumCaution : PopupType.Medium);
            }
        }

        if (at.MapId == MapId.Nullspace)
            return;

        if (shattered)
            _psionics.Shimmer(_transform.ToCoordinates(at), silence.Colour, silence.Radius);

        // Everything that was missed arrives at once. No user: the rush is nobody's shot.
        if (silence.Rush > 0f)
            _noise.Make(at, silence.Radius * RushReach, WGNoiseKind.Device, silence.Rush, field);
    }

    private static bool Within(MapCoordinates centre, float radius, MapCoordinates at)
    {
        return centre.MapId == at.MapId && (centre.Position - at.Position).LengthSquared() <= radius * radius;
    }

    /// <summary>Finds everyone standing in a silence and takes their voice and their hearing for a moment longer.</summary>
    private void Sweep(Entity<WGPsionicSilenceComponent> field, TimeSpan now)
    {
        var at = _transform.GetMapCoordinates(field);
        if (at.MapId == MapId.Nullspace)
            return;

        var silence = field.Comp;
        _mobs.Clear();
        _lookup.GetEntitiesInRange(at, silence.Radius, _mobs);
        foreach (var mob in _mobs)
        {
            if (HasComp<WGChamberOccupantComponent>(mob) || !Within(at, silence.Radius, _transform.GetMapCoordinates(mob)))
                continue;

            var fresh = !HasComp<WGPsionicSilencedComponent>(mob);
            var silenced = EnsureComp<WGPsionicSilencedComponent>(mob);
            silenced.Until = now + Linger;
            if (!HasComp<DeafComponent>(mob))
            {
                EnsureComp<DeafComponent>(mob);
                silenced.Deafened = true;
            }

            _hush.Hush(mob, Linger, silence.Psion);
            silence.Inside.Add(mob);
            if (fresh)
                _popup.PopupEntity(Loc.GetString("wg-psionics-silence-enter"), mob, mob, PopupType.Medium);

            if (!silence.Wrong || _psionics.IsPsion(mob))
                continue;

            silenced.WrongUntil = now + Linger;
            SetWrong((mob, silenced), silence.Slow, silence.Spread);
        }
    }

    /// <summary>How much a silence slows someone and shakes their aim. 1 and 1 leave them alone.</summary>
    private void SetWrong(Entity<WGPsionicSilencedComponent> ent, float slow, float spread)
    {
        if (MathHelper.CloseTo(ent.Comp.Slow, slow) && MathHelper.CloseTo(ent.Comp.Spread, spread))
            return;

        ent.Comp.Slow = slow;
        ent.Comp.Spread = spread;
        Dirty(ent);
        RefreshBody(ent);
    }

    private void RefreshBody(EntityUid uid)
    {
        _speed.RefreshMovementSpeedModifiers(uid);
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (HasComp<GunComponent>(held))
                _gun.RefreshModifiers(new Entity<GunComponent?>(held, null));
        }
    }

    private void OnSilencedShutdown(Entity<WGPsionicSilencedComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        if (ent.Comp.Deafened)
            RemCompDeferred<DeafComponent>(ent);

        if (ent.Comp.Slow >= 1f && ent.Comp.Spread <= 1f)
            return;

        // The component is still here while it shuts down, so it has to stop counting first.
        ent.Comp.Slow = 1f;
        ent.Comp.Spread = 1f;
        RefreshBody(ent);
    }

    /// <summary>A psion inside a silence hears nothing at all, and draws as if sunk.</summary>
    private void OnListen(ref WGPsionicListenEvent args)
    {
        if (!InSilence(args.Psion))
            return;

        args.Loudness = 0f;

        // Whatever has stopped them drawing altogether still has.
        if (args.Multiplier > 0f)
            args.Multiplier = Math.Max(args.Multiplier, _cfg.GetCVar(WGPsionicsCVars.DrawSunk));
    }

    /// <summary>A shot or a blast inside a bubble cracks it. Inside a total silence it never made a sound.</summary>
    private void OnNoise(ref WGNoiseEvent args)
    {
        if (!TryGetSilence(args.At, out var deepest) || deepest.Comp.Total)
            return;

        var cracks = args.Kind.HasFlag(WGNoiseKind.Blast) ? 2 : 1;
        var query = EntityQueryEnumerator<WGPsionicSilenceComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var silence, out var xform))
        {
            if (Within((uid, silence), xform, args.At))
                Crack((uid, silence), cracks);
        }
    }

    /// <summary>Nothing with a voice speaks inside a silence: not a person, not a machine. Hands still sign.</summary>
    private void OnSpeakAttempt(SpeakAttemptEvent args)
    {
        if (!args.Cancelled && InSilence(args.Uid) && _language.GetLanguage(args.Uid).SpeechOverride.RequireSpeech)
            args.Cancel();
    }

    /// <summary>No voice on the radio leaves a silence. A machine's own alert is not a voice.</summary>
    private void OnRadioSend(ref RadioSendAttemptEvent args)
    {
        if (!args.Cancelled && args.Jammable && InSilence(args.RadioSource))
            args.Cancelled = true;
    }

    /// <summary>A radio inside a silence plays nothing.</summary>
    private void OnRadioReceive(ref RadioReceiveAttemptEvent args)
    {
        if (!args.Cancelled && InSilence(args.RadioReceiver))
            args.Cancelled = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var fields = EntityQueryEnumerator<WGPsionicSilenceComponent>();
        while (fields.MoveNext(out var uid, out var silence))
        {
            if (now >= silence.Until)
            {
                End((uid, silence), false);
                continue;
            }

            if (now < silence.NextCheck)
                continue;

            silence.NextCheck = now + CheckEvery;
            Sweep((uid, silence), now);
        }

        var silenced = EntityQueryEnumerator<WGPsionicSilencedComponent>();
        while (silenced.MoveNext(out var uid, out var comp))
        {
            if (now >= comp.Until)
                RemCompDeferred<WGPsionicSilencedComponent>(uid);
            else if (now >= comp.WrongUntil)
                SetWrong((uid, comp), 1f, 1f);
        }
    }
}
