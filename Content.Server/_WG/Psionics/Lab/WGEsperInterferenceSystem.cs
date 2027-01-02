using Content.Server._WG.Psionics.Counters;
using Content.Server._WG.Psionics.Focus;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Counters;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Content.Shared.Power;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>A generator only Espers can hear. It needs power, reaches as far as it can see, and is set from the lab console.</summary>
[RegisterComponent]
public sealed partial class WGEsperInterferenceComponent : Component
{
    [DataField]
    public WGEsperInterferenceLevel Level = WGEsperInterferenceLevel.Off;

    /// <summary>Tiles it reaches. Walls and shut doors stop it; glass doesn't.</summary>
    [DataField]
    public float Range = 13f;

    [DataField]
    public SoundSpecifier Whine = new SoundPathSpecifier("/Audio/Effects/inneranomaly.ogg",
        AudioParams.Default.WithVolume(-10f).WithPitchScale(1.9f).WithMaxDistance(15f));
}

/// <summary>An Esper standing in interference, and how much of it. Kept so they are only told when it changes.</summary>
[RegisterComponent]
public sealed partial class WGEsperInterferedComponent : Component
{
    public WGEsperInterferenceLevel Level;

    public TimeSpan NextWhine;
}

/// <summary>
/// The dog whistle. Where a generator reaches, powers cost more, only the shallow ones work or none do. Nothing about it
/// is shown or played to anyone who isn't an Esper.
/// </summary>
public sealed partial class WGEsperInterferenceSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGPsionicFocusSystem _focus = default!;
    [Dependency] private WGSuppressionCollarSystem _collar = default!;

    /// <summary>Going still is not a power, so no setting takes it away.</summary>
    public static readonly ProtoId<WGPsionicPowerPrototype> BeStill = "WGPsionicBeStill";

    private const float DrawFactor = 0.5f;
    private static readonly TimeSpan WhineEvery = TimeSpan.FromSeconds(5.5);

    private float _accumulator;
    private readonly List<(EntityUid Psion, WGEsperInterferenceLevel Level, EntityUid? Source)> _found = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEsperInterferenceComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGEsperInterferenceComponent, PowerChangedEvent>(OnPower);
        SubscribeLocalEvent<WGPsionicCastAttemptEvent>(OnCastAttempt);
        SubscribeLocalEvent<WGPsionicListenEvent>(OnListen);
    }

    private void OnStartup(Entity<WGEsperInterferenceComponent> ent, ref ComponentStartup args)
    {
        Show(ent);
    }

    private void OnPower(Entity<WGEsperInterferenceComponent> ent, ref PowerChangedEvent args)
    {
        Show(ent);
    }

    public void SetLevel(Entity<WGEsperInterferenceComponent> ent, WGEsperInterferenceLevel level)
    {
        ent.Comp.Level = level;
        Show(ent);
    }

    private void Show(Entity<WGEsperInterferenceComponent> ent)
    {
        _appearance.SetData(ent, WGEsperLabControlVisuals.Interference,
            Running(ent) ? ent.Comp.Level : WGEsperInterferenceLevel.Off);
    }

    /// <summary>Whether a generator is anchored, powered and set to anything.</summary>
    public bool Running(Entity<WGEsperInterferenceComponent> ent)
    {
        return ent.Comp.Level != WGEsperInterferenceLevel.Off && Transform(ent).Anchored && _power.IsPowered(ent);
    }

    /// <summary>
    /// The strongest interference on someone, and what it comes from: a generator that reaches them, or a collar round
    /// their own neck.
    /// </summary>
    public WGEsperInterferenceLevel At(EntityUid uid, out EntityUid? source)
    {
        var room = Around(uid, out source);
        var worn = _collar.Strongest(uid, out var collar);
        if (worn <= room)
            return room;

        source = collar;
        return worn;
    }

    /// <summary>The strongest interference that reaches a place, asleep or not, from a generator, whatever anyone there wears.</summary>
    public WGEsperInterferenceLevel Around(EntityUid uid, out EntityUid? source)
    {
        var level = WGEsperInterferenceLevel.Off;
        source = null;
        var here = _transform.GetMapCoordinates(uid);
        var query = AllEntityQuery<WGEsperInterferenceComponent>();
        while (query.MoveNext(out var generator, out var comp))
        {
            if (comp.Level <= level || !Running((generator, comp)))
                continue;

            var there = _transform.GetMapCoordinates(generator);
            if (!there.InRange(here, comp.Range) || !_examine.InRangeUnOccluded(generator, uid, comp.Range))
                continue;

            level = comp.Level;
            source = generator;
        }

        return level;
    }

    private void OnCastAttempt(ref WGPsionicCastAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        var level = At(args.Psion, out _);
        if (!WGEsperInterference.Allows(level, args.Power))
        {
            args.Cancel(level == WGEsperInterferenceLevel.Silence ? "wg-esper-interference-silence" : "wg-esper-interference-suppress");
            return;
        }

        args.ExtraCost += WGEsperInterference.ExtraCost(level, args.Power);
        if (!WGEsperInterference.CanBorrow(level))
            args.NoBorrow = true;
    }

    private void OnListen(ref WGPsionicListenEvent args)
    {
        if (At(args.Psion, out _) != WGEsperInterferenceLevel.Off)
            args.Multiplier *= DrawFactor;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < 0.5f)
            return;
        _accumulator = 0f;

        _found.Clear();
        var psions = EntityQueryEnumerator<WGPsionComponent>();
        while (psions.MoveNext(out var uid, out _))
        {
            _found.Add((uid, At(uid, out var source), source));
        }

        var now = _timing.CurTime;
        foreach (var (uid, level, source) in _found)
        {
            Felt(uid, level, source, now);
        }
    }

    /// <summary>Tells an Esper when the interference round them changes, whines at them, and breaks what they hold open.</summary>
    private void Felt(EntityUid uid, WGEsperInterferenceLevel level, EntityUid? source, TimeSpan now)
    {
        if (TryComp<WGPsionComponent>(uid, out var psion) && psion.Interference != level)
        {
            psion.Interference = level;
            Dirty(uid, psion);
        }

        var felt = CompOrNull<WGEsperInterferedComponent>(uid);
        if (level == WGEsperInterferenceLevel.Off)
        {
            if (felt == null)
                return;

            RemComp<WGEsperInterferedComponent>(uid);
            _popup.PopupEntity(Loc.GetString("wg-esper-interference-off"), uid, uid);
            return;
        }

        felt ??= EnsureComp<WGEsperInterferedComponent>(uid);
        if (felt.Level != level)
        {
            felt.Level = level;
            _popup.PopupEntity(Loc.GetString($"wg-esper-interference-felt-{WGEsperInterference.Key(level)}"), uid, uid, PopupType.MediumCaution);
        }

        if (TryComp<WGPsionicFocusComponent>(uid, out var focus) && _proto.TryIndex(focus.Power, out var power) && !WGEsperInterference.Allows(level, power))
            _focus.End(uid);

        if (source is not { } from || now < felt.NextWhine || !HasComp<ActorComponent>(uid))
            return;

        var whine = CompOrNull<WGEsperInterferenceComponent>(from)?.Whine ?? CompOrNull<WGSuppressionCollarComponent>(from)?.Whine;
        if (whine == null)
            return;

        felt.NextWhine = now + WhineEvery;
        _audio.PlayEntity(whine, uid, from);
    }
}
