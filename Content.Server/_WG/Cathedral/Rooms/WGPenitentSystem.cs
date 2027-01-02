using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.World;
using Content.Server.Popups;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared.Alert;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Rooms;

/// <summary>On a visitor who goes round the Shard's chapels: which of them have marked them.</summary>
[RegisterComponent, Access(typeof(WGPenitentSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGPenitentComponent : Component
{
    /// <summary>The chapels they have stood in, in the order they came to them.</summary>
    [ViewVariables]
    public readonly List<WGCathedralChapelKind> Marks = new();

    /// <summary>The chapel they stand still in, and since when.</summary>
    [ViewVariables]
    public WGCathedralChapelKind? In;

    [ViewVariables]
    public TimeSpan Since;

    /// <summary>When running can next cost them a mark.</summary>
    [ViewVariables]
    public TimeSpan NextLoss;

    /// <summary>They have shot, stolen or broken something, and until then no chapel has them.</summary>
    [ViewVariables]
    public TimeSpan Shunned;
}

/// <summary>The Penitent's Way: visiting every chapel without running opens the church's doors without the toll. Beadles leave penitents be.</summary>
public sealed partial class WGPenitentSystem : EntitySystem
{
    /// <summary>How many chapels there are to go to.</summary>
    private const int All = 6;

    private static readonly ProtoId<AlertPrototype> Alert = "WGPenitentsWay";
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(0.5), Loses = TimeSpan.FromSeconds(10);

    /// <summary>How long it takes in each. A stroke that is stood through there counts for all of it.</summary>
    public static readonly TimeSpan Stands = TimeSpan.FromSeconds(15);

    /// <summary>For how long after they have hurt or broken something no chapel marks somebody.</summary>
    public static readonly TimeSpan Shuns = TimeSpan.FromSeconds(WGCathedralBreath.Length * 3);

    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGLastBlowSystem _blows = default!;

    private TimeSpan _next;

    /// <summary>Whether the church's doors open for somebody without the toll.</summary>
    public bool IsPenitent(EntityUid mob)
    {
        return CompOrNull<WGPenitentComponent>(mob) is { Marks.Count: >= All };
    }

    /// <summary>Whether somebody is on the Way: at least one chapel has marked them.</summary>
    public bool OnTheWay(EntityUid mob)
    {
        return CompOrNull<WGPenitentComponent>(mob) is { Marks.Count: > 0 };
    }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralHeardEvent>(OnHeard);
    }

    /// <summary>Violence, a theft or something broken.</summary>
    private void OnHeard(ref WGCathedralHeardEvent args)
    {
        if (args.Amount < WGSuspicion.Broke)
            return;

        foreach (var one in _blows.Blamed(args.Mob))
        {
            Shun(one);
        }
    }

    /// <summary>Takes every mark from somebody, and has the chapels leave them alone for a while.</summary>
    public void Shun(EntityUid mob)
    {
        if (!_world.OnWorld(Transform(_world.Outside(mob)).MapUid) || _world.Belongs(mob))
            return;

        var way = EnsureComp<WGPenitentComponent>(mob);
        way.Shunned = _timing.CurTime + Shuns;
        way.In = null;
        if (way.Marks.Count == 0)
            return;

        way.Marks.Clear();
        _world.Show(mob, Loc.GetString("wg-cathedral-penitent-shunned"), PopupType.MediumCaution);
        Show((mob, way));
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var ways = EntityQueryEnumerator<WGPenitentComponent>();
        while (ways.MoveNext(out var uid, out var walked))
        {
            // Up a stair, in the crypts or on their back they are still on it.
            if (HasComp<WGCathedralVisitorComponent>(uid))
                continue;

            walked.In = null;
            if (_world.OnWorld(Transform(_world.Outside(uid)).MapUid) && !_world.Belongs(uid))
                continue;

            // They have gone home, or joined.
            _alerts.ClearAlert(uid, Alert);
            RemCompDeferred<WGPenitentComponent>(uid);
        }

        var held = _stroke.Held;
        var visitors = EntityQueryEnumerator<WGCathedralVisitorComponent>();
        while (visitors.MoveNext(out var uid, out var visitor))
        {
            if (visitor.Mute)
                continue;

            var way = CompOrNull<WGPenitentComponent>(uid);
            if ((visitor.Conduct & WGConduct.Runs) != 0)
            {
                if (way == null)
                    continue;

                way.In = null;
                // Where the song doesn't carry no chapel knows of it.
                if (way.Marks.Count == 0 || visitor.Quiet || now < way.NextLoss)
                    continue;

                way.NextLoss = now + Loses;
                way.Marks.RemoveAt(way.Marks.Count - 1);
                _popup.PopupEntity(Loc.GetString("wg-cathedral-penitent-ran"), uid, uid, PopupType.MediumCaution);
                Show((uid, way));
                continue;
            }

            // Nobody gets out of a hunt by standing in a chapel.
            if ((visitor.Conduct & WGConduct.Walks) != 0 || visitor.Worst >= WGSuspicion.Hunted || _chapels.Near(uid) is not { } chapel)
            {
                if (way != null)
                    way.In = null;
                continue;
            }

            way ??= EnsureComp<WGPenitentComponent>(uid);
            if (way.Marks.Contains(chapel.Kind) || now < way.Shunned)
                continue;

            if (way.In != chapel.Kind)
            {
                way.In = chapel.Kind;
                way.Since = now;
                continue;
            }

            if (!held && now - way.Since < Stands)
                continue;

            Mark((uid, way), chapel.Kind);
        }
    }

    /// <summary>One chapel has marked them.</summary>
    public void Mark(Entity<WGPenitentComponent> ent, WGCathedralChapelKind kind)
    {
        ent.Comp.In = null;
        if (ent.Comp.Marks.Contains(kind))
            return;

        ent.Comp.Marks.Add(kind);
        ent.Comp.NextLoss = _timing.CurTime + Loses;
        _popup.PopupEntity(Loc.GetString(ent.Comp.Marks.Count >= All ? "wg-cathedral-penitent-all" : "wg-cathedral-penitent-mark", ("left", All - ent.Comp.Marks.Count)), ent, ent, PopupType.Medium);
        Show(ent);
    }

    private void Show(Entity<WGPenitentComponent> ent)
    {
        if (ent.Comp.Marks.Count == 0)
            _alerts.ClearAlert(ent.Owner, Alert);
        else
            _alerts.ShowAlert(ent.Owner, Alert, (short) ent.Comp.Marks.Count);
    }
}
