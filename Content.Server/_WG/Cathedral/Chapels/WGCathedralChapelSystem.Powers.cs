using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Server._NF.Radio;
using Content.Server._WG.Lattice;
using Content.Server._WG.Remade.Conversion;
using Content.Server.Mind;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Containers;

namespace Content.Server._WG.Cathedral.Chapels;

/// <summary>What the chapels do for whoever has them: the bellows' song, the bell, and the dead who get up.</summary>
public sealed partial class WGCathedralChapelSystem
{
    /// <summary>Drift a visitor takes each second while the organ plays, and how far it goes; what they lose of it once it is theirs.</summary>
    private const float Sung = 0.12f, SungTo = 45f, Eased = 0.5f;

    /// <summary>The share of the letters lost from what is said over a radio.</summary>
    private const float Garbled = 0.3f;

    /// <summary>Most of the dead who get up at one stroke, and how long each has lain there by then: from the end of one stroke to the next.</summary>
    private const int MostRise = 6;
    private static readonly TimeSpan Lies = TimeSpan.FromSeconds(WGCathedralBreath.Stroke);

    /// <summary>How long everyone kneels when the turned bell is rung, and before it can be rung for that again.</summary>
    private static readonly TimeSpan Kneels = TimeSpan.FromSeconds(60), CalmAgain = TimeSpan.FromSeconds(WGCathedralBreath.Length * WGCathedralBreath.Round);

    [Dependency] private MindSystem _minds = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private WGCathedralAlarmSystem _alarm = default!;
    [Dependency] private WGCathedralRemainsSystem _remains = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;
    [Dependency] private WGRemadeConversionSystem _remade = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private readonly Dictionary<EntityUid, TimeSpan> _fell = new();
    private TimeSpan _nextSung, _calmAgain;

    private void InitializePowers()
    {
        SubscribeLocalEvent<MobStateChangedEvent>(OnDied);
        SubscribeLocalEvent<WGBellRungEvent>(OnBell);
        SubscribeLocalEvent<RadioTransformMessageEvent>(OnRadio);
    }

    private void UpdatePowers(TimeSpan now)
    {
        // Every second and no less often: a head that nothing fed for one starts to clear.
        if (now < _nextSung)
            return;

        _nextSung = now + TimeSpan.FromSeconds(1);
        var (sung, eased) = (Has(WGCathedralChapelKind.OrganLoft), Turned(WGCathedralChapelKind.OrganLoft));
        if (!sung && !eased)
            return;

        foreach (var (_, mob) in _world.Visitors())
        {
            if (sung && CompOrNull<WGCathedralLayerComponent>(Transform(mob).MapUid)?.Ground == true && !_quiet.IsQuiet(mob))
                _drift.Add(mob, Sung, WGDriftFlavour.Unmooring, SungTo);
            else if (eased)
                _drift.Calm(mob, Eased);
        }
    }

    /// <summary>Radios on the Shard carry noise while the organ plays; once it is turned it is the Choir's that do. None does where the song doesn't carry.</summary>
    private void OnRadio(ref RadioTransformMessageEvent args)
    {
        if (!_world.OnWorld(Transform(args.RadioSource).MapUid) || _quiet.IsQuiet(args.RadioSource) || !TryGet(WGCathedralChapelKind.OrganLoft, out _, out var loft))
            return;

        var theirs = _world.IsChoir(args.MessageSource);
        if (loft.State == WGChapelState.Turned ? theirs : !theirs && IsWorked(loft))
            args.Message = WGLatticeMath.Garble(args.Message, Garbled, (int) _timing.CurTick.Value);
    }

    /// <summary>Notes everybody who dies on the world. Whoever is brought here dead didn't, nor did a corpse that is made here.</summary>
    private void OnDied(MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            _fell.Remove(args.Target);
        else if ((HasComp<WGPilgrimComponent>(args.Target) || HasComp<HumanoidAppearanceComponent>(args.Target)) && _world.OnWorld(Transform(args.Target).MapUid)
                 && MetaData(args.Target).CreationTick != _timing.CurTick)
            _fell[args.Target] = _timing.CurTime;
    }

    /// <summary>Whether no player may still come back to a body.</summary>
    private bool IsLeft(EntityUid body)
    {
        return !_minds.TryGetMind(body, out _, out var mind) || mind.UserId == null;
    }

    /// <summary>
    /// Whoever has lain dead through a whole breath gets up on the stroke, as something else, if the song carries to them and there aren't too many of them
    /// about. Shut away over a stroke, they stay down for good.
    /// </summary>
    private void Raise(TimeSpan now)
    {
        var (risen, most) = (0, Math.Min(MostRise, WGCathedralCrowd.Risen(_world.Crowd()) - _remains.Up));
        foreach (var (body, fell) in new Dictionary<EntityUid, TimeSpan>(_fell))
        {
            if (TerminatingOrDeleted(body) || !_mobs.IsDead(body) || _containers.IsEntityInContainer(body))
            {
                _fell.Remove(body);
                continue;
            }

            if (risen >= most || now - fell < Lies || !Has(WGCathedralChapelKind.CharnelHouse)
                || !_world.OnWorld(Transform(body).MapUid) || !IsLeft(body) || _quiet.IsQuiet(body))
                continue;

            _fell.Remove(body);
            if (_remade.TryStartConversion(body, instant: true))
                risen++;
        }
    }

    /// <summary>Pulling the great bell raises the alarm. On a turned Belfry it makes everyone on the roads kneel for a minute and forget.</summary>
    private void OnBell(ref WGBellRungEvent args)
    {
        if (args.Handled || !TryGet(WGCathedralChapelKind.Belfry, out var ground, out var belfry) || !_world.OnWorld(Transform(args.Bell).MapUid)
            || belfry.State == WGChapelState.Broken)
            return;

        args.Handled = true;
        var now = _timing.CurTime;
        if (belfry.State == WGChapelState.Stands)
        {
            if (!_alarm.Ring(_transform.GetWorldPosition(args.User)))
                _popup.PopupEntity(Loc.GetString("wg-cathedral-bell-still"), args.Bell, args.User);
            return;
        }

        if (now < _calmAgain || !_table.TryGetTable(out var table) || table.Value.Owner != ground.Owner)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-bell-still"), args.Bell, args.User);
            return;
        }

        _calmAgain = now + CalmAgain;
        _table.Kneel(table.Value, Kneels);
        _news.Forgive();
        _alarm.Still();
        foreach (var (_, mob, _) in _world.Present())
        {
            _world.Show(mob, Loc.GetString("wg-cathedral-bell-calms"), PopupType.Medium);
        }
    }
}

/// <summary>Raised broadcast as somebody rings a great bell. Whoever does something about it sets <see cref="Handled"/>.</summary>
[ByRefEvent]
public record struct WGBellRungEvent(EntityUid Bell, EntityUid User)
{
    public bool Handled;
}
