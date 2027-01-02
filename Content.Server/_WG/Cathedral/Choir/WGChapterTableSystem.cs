using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.World;
using Content.Server.Administration.Logs;
using Content.Server.Popups;
using Content.Shared._WG.Cathedral.Choir;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Choir;

/// <summary>The chart on the Chapter House's table: what has been settled of the next rising, and what somebody has put forward.</summary>
[RegisterComponent, Access(typeof(WGChapterTableSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGChapterTableComponent : Component
{
    [ViewVariables]
    public WGChapterPlan Plan;

    [ViewVariables]
    public WGChapterPlan? Proposed;

    [ViewVariables]
    public EntityUid? By;

    /// <summary>Until when somebody else can agree.</summary>
    [ViewVariables]
    public TimeSpan Until;

    /// <summary>A visitor has torn it up. Nobody plans the next rising, and it stays so until that has come and gone.</summary>
    [ViewVariables]
    public bool Torn;

    /// <summary>How often the world goes under until then.</summary>
    [ViewVariables]
    public int Mends;
}

/// <summary>Where the Choir choose the next rising's place and feast. It takes two of them, or one if there is only one.</summary>
public sealed partial class WGChapterTableSystem : EntitySystem
{
    /// <summary>What tearing it up counts for with every squad.</summary>
    private const float Heard = 30f;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1), Agree = TimeSpan.FromSeconds(60), Tears = TimeSpan.FromSeconds(4);

    [Dependency] private AppearanceSystem _looks = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGChapterTableComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<WGChapterTableComponent, WGChapterReadMessage>(OnRead);
        SubscribeLocalEvent<WGChapterTableComponent, WGChapterPlanMessage>(OnPlan);
        SubscribeLocalEvent<WGChapterTableComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<WGChapterTableComponent, WGTearChartDoAfterEvent>(OnTorn);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var tables = EntityQueryEnumerator<WGChapterTableComponent>();
        while (tables.MoveNext(out var uid, out var table))
        {
            if (table.Proposed == null || now < table.Until)
                continue;

            table.Proposed = null;
            table.By = null;
            Show((uid, table));
        }
    }

    /// <summary>What was planned is spent once it has risen, and under again somebody has put the chart together.</summary>
    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        var phase = args.World.Comp.Phase;
        var tables = EntityQueryEnumerator<WGChapterTableComponent>();
        while (tables.MoveNext(out var uid, out var table))
        {
            if (phase == WGCathedralPhase.Up)
                table.Plan = default;
            if (phase != WGCathedralPhase.Under)
                (table.Proposed, table.By) = (null, null);
            else if (args.From == WGCathedralPhase.Sinking && table.Torn && --table.Mends <= 0)
                table.Torn = false;

            Look((uid, table));
            Show((uid, table));
        }
    }

    /// <summary>Their window asks for the chart too, but it can ask before it counts as open here.</summary>
    private void OnOpened(Entity<WGChapterTableComponent> ent, ref BoundUIOpenedEvent args)
    {
        Show(ent);
    }

    private void OnRead(Entity<WGChapterTableComponent> ent, ref WGChapterReadMessage args)
    {
        Show(ent);
    }

    private void Look(Entity<WGChapterTableComponent> ent)
    {
        _looks.SetData(ent, WGChapterTableVisuals.Chart, ent.Comp.Torn ? WGChapterChart.Torn : ent.Comp.Plan != default ? WGChapterChart.Pinned : WGChapterChart.Bare);
    }

    private void Show(Entity<WGChapterTableComponent> ent)
    {
        if (!_ui.IsUiOpen(ent.Owner, WGChapterTableUiKey.Key) || !_world.TryGetWorld(out var world))
            return;

        var places = _world.Worlds(world.Value).Select(place => new WGChapterPlace(place.Name, place.From.X, place.From.Y)).ToList();
        var feasts = _proto.EnumeratePrototypes<WGCathedralFeastPrototype>().Select(feast => feast.ID).Order().ToList();
        foreach (var actor in _ui.GetActors(ent.Owner, WGChapterTableUiKey.Key))
        {
            var mayPlan = _world.IsChoir(actor);
            _ui.ServerSendUiMessage(ent.Owner, WGChapterTableUiKey.Key, new WGChapterTableState(places, feasts, ent.Comp.Plan, mayPlan ? ent.Comp.Proposed : null,
                mayPlan && ent.Comp.By is { } by && !TerminatingOrDeleted(by) ? Name(by) : null, ent.Comp.Until, mayPlan,
                world.Value.Comp.Phase == WGCathedralPhase.Under, ent.Comp.Torn), actor);
        }
    }

    private void OnPlan(Entity<WGChapterTableComponent> ent, ref WGChapterPlanMessage args)
    {
        PutForward(ent, args.Actor, args.Plan);
    }

    /// <summary>Puts a plan forward, or settles it if another has put the same one forward. True once it is settled.</summary>
    public bool PutForward(Entity<WGChapterTableComponent> ent, EntityUid by, WGChapterPlan plan)
    {
        if (!_world.IsChoir(by) || ent.Comp.Torn || !_world.TryGetWorld(out var world) || world.Value.Comp.Phase != WGCathedralPhase.Under)
            return false;

        Vector2? near = null;
        if (plan.World is { } name)
        {
            var places = _world.Worlds(world.Value).Where(place => place.Name == name).ToList();
            if (places.Count == 0)
                return false;

            near = places[0].At;
        }

        if (plan.Feast != null && !_proto.HasIndex<WGCathedralFeastPrototype>(plan.Feast))
            return false;

        if (ent.Comp.Proposed is not { } proposed || proposed != plan || ent.Comp.By == by || _timing.CurTime >= ent.Comp.Until)
        {
            if (Members() > 1)
            {
                ent.Comp.Proposed = plan;
                ent.Comp.By = by;
                ent.Comp.Until = _timing.CurTime + Agree;
                _popup.PopupEntity(Loc.GetString("wg-cathedral-chapter-forward"), ent);
                Show(ent);
                return false;
            }
        }

        if (!_world.Plan(world.Value, near, plan.Feast is { } feast ? new ProtoId<WGCathedralFeastPrototype>(feast) : (ProtoId<WGCathedralFeastPrototype>?) null))
            return false;

        ent.Comp.Plan = plan;
        ent.Comp.Proposed = null;
        ent.Comp.By = null;
        _popup.PopupEntity(Loc.GetString("wg-cathedral-chapter-settled"), ent);
        _log.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(by):player} settled the Shard's next rising: near {plan.World ?? "anywhere"}, keeping {plan.Feast ?? "anything"}");
        Look(ent);
        Show(ent);
        return true;
    }

    /// <summary>How many of the Choir are played now.</summary>
    private int Members()
    {
        var members = 0;
        var all = EntityQueryEnumerator<WGChoirMemberComponent, ActorComponent>();
        while (all.MoveNext(out _, out _, out _))
        {
            members++;
        }

        return members;
    }

    private void OnVerbs(Entity<WGChapterTableComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Torn || _world.IsChoir(args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-cathedral-chapter-tear"),
            Act = () => _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, Tears, new WGTearChartDoAfterEvent(), ent, ent) { BreakOnMove = true, NeedHand = true }),
        });
    }

    private void OnTorn(Entity<WGChapterTableComponent> ent, ref WGTearChartDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        Tear(ent, args.User);
    }

    /// <summary>Tears the chart up. The next rising is as if nobody had planned it, and the beadles hear of it.</summary>
    public void Tear(Entity<WGChapterTableComponent> ent, EntityUid by)
    {
        if (ent.Comp.Torn)
            return;

        ent.Comp.Torn = true;
        ent.Comp.Mends = 1;
        ent.Comp.Plan = default;
        ent.Comp.Proposed = null;
        ent.Comp.By = null;
        // While it is up, the one that can still be planned is the one after.
        if (_world.TryGetWorld(out var world) && !_world.Plan(world.Value, null, null))
            ent.Comp.Mends = 2;

        var xform = Transform(ent);
        if (HasComp<WGCathedralLayerComponent>(xform.MapUid))
            _garrison.Noise(_transform.GetWorldPosition(xform), Heard);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-chapter-torn"), ent, by);
        Look(ent);
        Show(ent);
    }
}
