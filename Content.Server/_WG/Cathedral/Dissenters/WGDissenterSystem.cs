using System.Numerics;
using Content.Server._NF.Bank;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Procession;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Numob;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server._WG.BankLedger;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Mobs.Systems;
using Content.Shared._WG.BankLedger;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Dissenters;

/// <summary>The Shard's people who are awake. They follow visitors, beadles want them back, and a station pays for bringing one in.</summary>
public sealed partial class WGDissenterSystem : EntitySystem
{
    /// <summary>What there is for somebody who is brought to a station, awake.</summary>
    public const int Worth = 40000;

    /// <summary>Tiles from which a beadle sees that they are out of step, and from which it takes them back.</summary>
    private const float SeenFrom = 8f, Takes = 1.7f;

    /// <summary>Tiles within which they mind the word being said.</summary>
    private const float Minds = 6f;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(0.5), Thinks = TimeSpan.FromSeconds(1.5), CallsAgain = TimeSpan.FromSeconds(20);

    /// <summary>How long the beadle who called out comes after them.</summary>
    private static readonly TimeSpan Fetches = TimeSpan.FromSeconds(12);

    private const string Fetching = "astray";

    /// <summary>How long they are seen about a station, when they tell what they know, and how much of a while is told at a time.</summary>
    private static readonly TimeSpan StayFor = TimeSpan.FromMinutes(5), TellsAfter = TimeSpan.FromSeconds(7), Told = TimeSpan.FromMinutes(5);

    [Dependency] private BankSystem _bank = default!;
    [Dependency] private WGBankLedgerSystem _bankLedger = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private IChatManager _chats = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralProcessionSystem _procession = default!;
    [Dependency] private WGGoesAlongSystem _along = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGLongWalkSystem _walks = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobOrderAuthorityEvent>(OnAsked);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        InitializeHides();
    }

    /// <summary>Whether somebody is awake for good: they aren't one voice with the rest any more.</summary>
    public bool IsAwake(EntityUid uid) => HasComp<WGDissenterComponent>(uid) || HasComp<WGInHidingComponent>(uid);

    /// <summary>Has one of the Shard's people be themselves again. They say what they have to, and go with somebody if there is anybody.</summary>
    public void Free(EntityUid uid, EntityUid? by, string? line)
    {
        _table.SetEyes(uid, true);
        RemComp<WGWatcherComponent>(uid);
        RemComp<WGRunnerComponent>(uid);
        if (TryComp<HTNComponent>(uid, out var htn))
            _htn.SetHTNEnabled((uid, htn), true);

        // They go where whoever leads them goes, and open the doors for themselves.
        EnsureComp<MobDoorUseComponent>(uid);
        _npc.SetBlackboard(uid, NPCBlackboard.NavInteract, true);
        var free = EnsureComp<WGDissenterComponent>(uid);
        free.By = by;
        free.Line = line;
        free.Says = _timing.CurTime + Thinks;
        // Until they have said it they stand where they are.
        _commands.Command(uid, MobCommand.Hold(Transform(uid).Coordinates, issuer: MobOrdersSystem.OrderIssuer, priority: MobCommand.Encounter));
    }

    /// <summary>Has one of them go with somebody.</summary>
    public void Follow(Entity<WGDissenterComponent?> ent, EntityUid by)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        ent.Comp.By = by;
        _along.Leave(ent);
        _along.With(ent, by, issuer: MobOrdersSystem.OrderIssuer);
    }

    /// <summary>Who somebody goes with now.</summary>
    public EntityUid? Leader(EntityUid uid)
    {
        if (TryComp<MobCommandComponent>(uid, out var command) && command is { Kind: MobCommandKind.Follow, Target: { } target } && !TerminatingOrDeleted(target))
            return target;

        return _along.IsBehind(uid) && Comp<WGGoesAlongComponent>(uid).Leader is var leader && !TerminatingOrDeleted(leader) ? leader : null;
    }

    /// <summary>They go with anybody who isn't of the Choir.</summary>
    private void OnAsked(ref MobOrderAuthorityEvent args)
    {
        if (HasComp<WGDissenterComponent>(args.Mob) && !_world.Belongs(args.Commander))
            args.Allowed = true;
    }

    /// <summary>They can't hear the word any more without looking behind them.</summary>
    private void OnSpoke(EntitySpokeEvent args)
    {
        if (args.IsWhisper || args.Channel != null || !args.IsVoiced() || IsAwake(args.Source) || !_world.OnWorld(Transform(args.Source).MapUid) || !WGCathedralAgreementSystem.HasWord(args.Message))
            return;

        var at = _transform.GetMapCoordinates(args.Source);
        var all = EntityQueryEnumerator<HTNComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID != at.MapId || !IsAwake(uid) || !_mobs.IsAlive(uid) || (_transform.GetWorldPosition(xform) - at.Position).Length() > Minds)
                continue;

            _table.Say(uid, Loc.GetString("wg-cathedral-dissenter-word"));
            return;
        }
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        UpdateHides(now);
        var all = EntityQueryEnumerator<WGDissenterComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var free, out var xform))
        {
            if (_mobs.IsAlive(uid))
                GoOn((uid, free), xform, now);
        }

        var gone = EntityQueryEnumerator<WGTakenBackComponent>();
        while (gone.MoveNext(out var uid, out var taken))
        {
            if (now - taken.Since > CallsAgain / 4 && _mobs.IsAlive(uid) && !_procession.Watched(uid))
                QueueDel(uid);
        }
    }

    private void GoOn(Entity<WGDissenterComponent> ent, TransformComponent xform, TimeSpan now)
    {
        var free = ent.Comp;
        if (free.Says is { } says)
        {
            if (now < says)
                return;

            free.Says = null;
            if (free.Line != null)
                _table.Say(ent, free.Line);
            if (free.By is { } by && !TerminatingOrDeleted(by))
                Follow((ent, free), by);
            else
                _commands.Clear(ent, MobOrdersSystem.OrderIssuer);
            return;
        }

        // Whoever led them is dead, or off without them: somebody else may ask, and until then they stay where they are.
        if ((Leader(ent) ?? free.By) is { } was && _world.OnWorld(xform.MapUid)
            && (TerminatingOrDeleted(was) || !_mobs.IsAlive(was) || !_world.OnWorld(Transform(_world.Outside(was)).MapUid)))
        {
            free.By = null;
            _along.Leave(ent);
            _commands.Clear(ent, MobOrdersSystem.OrderIssuer);
        }

        // A player can have told them to come along as well as anybody can who asks them.
        if (Leader(ent) is { } leader)
        {
            free.By = leader;
            _along.With(ent, leader, issuer: MobOrdersSystem.OrderIssuer);
        }
        else
            _along.Remind(ent);

        if (free.Ashore is { } ashore)
        {
            if (free.Tells is { } tells && now >= tells)
            {
                free.Tells = null;
                _table.Say(ent, Tells(now));
            }

            if (now - ashore > StayFor && !_procession.Watched(ent))
                QueueDel(ent);
            return;
        }

        if (_world.OnWorld(xform.MapUid))
        {
            LookFor(ent, xform, now);
            return;
        }

        if (!free.Quiet)
        {
            free.Quiet = true;
            _table.Say(ent, Loc.GetString("wg-cathedral-dissenter-quiet"));
        }

        if (_procession.AtAStation(ent))
            ComeHome(ent, now);
    }

    /// <summary>Has the beadles who see them call out, come for them and take them back.</summary>
    private void LookFor(Entity<WGDissenterComponent> ent, TransformComponent xform, TimeSpan now)
    {
        if (_containers.IsEntityInContainer(ent) || _procession.Covers(ent))
            return;

        var at = _transform.GetWorldPosition(xform);
        var watchers = EntityQueryEnumerator<WGWatcherComponent, TransformComponent>();
        while (watchers.MoveNext(out var uid, out var watcher, out var there))
        {
            if (!watcher.Beadle || there.MapUid != xform.MapUid || !_mobs.IsAlive(uid))
                continue;

            var off = (_transform.GetWorldPosition(there) - at).Length();
            if (off > SeenFrom || !_senses.CanSeeEntity(uid, ent, SeenFrom))
                continue;

            if (off <= Takes)
            {
                TakeBack(ent, uid);
                return;
            }

            if (now < ent.Comp.NextSeen)
                continue;

            ent.Comp.NextSeen = now + CallsAgain;
            _table.Say(uid, Loc.GetString("wg-cathedral-beadle-astray"));
            _commands.Command(uid, MobCommand.Follow(ent, Takes / 2f, Fetches, Fetching, MobCommand.Encounter));
            if (_garrison.SquadNumber(uid) is { } squad)
                _garrison.Tell(squad, at);
        }
    }

    /// <summary>They shut their eyes again, and walk back to where they came from.</summary>
    public void TakeBack(Entity<WGDissenterComponent> ent, EntityUid? by)
    {
        if (by is { } beadle)
        {
            _commands.Clear(beadle, Fetching);
            _table.Say(beadle, Loc.GetString("wg-cathedral-beadle-found"));
        }

        if (ent.Comp.By is { } led && TryComp<ActorComponent>(led, out var actor))
            _chats.DispatchServerMessage(actor.PlayerSession, Loc.GetString("wg-cathedral-dissenter-taken", ("name", Name(ent))));

        RemComp<WGDissenterComponent>(ent);
        _table.Say(ent, Loc.GetString("wg-cathedral-answer-3"));
        _along.Leave(ent);
        _table.SetEyes(ent, false);
        _commands.Clear(ent, MobOrdersSystem.OrderIssuer);
        WalkOff(ent);
        Log.Info($"{ToPrettyString(ent)} was taken back.");
    }

    /// <summary>Has one of the Shard's people walk home by themselves, and open the doors on the way. Once nobody sees them they are gone.</summary>
    public void WalkOff(EntityUid uid)
    {
        EnsureComp<WGTakenBackComponent>(uid).Since = _timing.CurTime;
        EnsureComp<MobDoorUseComponent>(uid);
        _npc.SetBlackboard(uid, NPCBlackboard.NavInteract, true);
        if (HomeOf(uid) is { } home)
            _walks.Send(uid, _transform.ToWorldPosition(home), 1.5f);
    }

    private void ComeHome(Entity<WGDissenterComponent> ent, TimeSpan now)
    {
        ent.Comp.Ashore = now;
        ent.Comp.Tells = now + TellsAfter;
        _table.Say(ent, Loc.GetString("wg-cathedral-dissenter-ashore"));
        var by = _procession.PaidFor(ent, ent.Comp.By);
        if (by is { } crew)
        {
            using (_bankLedger.Reason(WGBankLedgerKind.Reward, Loc.GetString("wg-bank-ledger-note-cathedral-home")))
                _bank.TryBankDeposit(crew, Worth);
            if (TryComp<ActorComponent>(crew, out var actor))
                _chats.DispatchServerMessage(actor.PlayerSession, Loc.GetString("wg-cathedral-dissenter-home", ("name", Name(ent)), ("pay", Worth)));
        }

        var home = new WGDissenterHomeEvent(ent, by);
        RaiseLocalEvent(ref home);
        Log.Info($"{ToPrettyString(ent)} was brought to a station by {(by is { } who ? ToPrettyString(who) : "nobody")}.");
    }

    /// <summary>One true thing about what the Shard does next.</summary>
    private string Tells(TimeSpan now)
    {
        if (!_world.TryGetWorld(out var found))
            return Loc.GetString("wg-cathedral-dissenter-tells-nothing");

        var world = found.Value.Comp;
        // Rather too soon than too late.
        var minutes = (int) (Math.Max(1, Math.Floor((_world.Due(world) - now) / Told)) * Told.TotalMinutes);
        if (world.Phase is WGCathedralPhase.Up or WGCathedralPhase.Sinking)
            return Loc.GetString("wg-cathedral-dissenter-tells-sinks", ("minutes", minutes));
        if (world.Phase == WGCathedralPhase.Tolling)
            return Loc.GetString("wg-cathedral-dissenter-tells-tolling");
        if (world.Chosen is { } spot)
            return Loc.GetString("wg-cathedral-dissenter-tells-spot", ("x", (int) spot.X), ("y", (int) spot.Y));
        if (world.AskedFor is { } feast && _proto.TryIndex<WGCathedralFeastPrototype>(feast, out var kept))
            return Loc.GetString("wg-cathedral-dissenter-tells-feast", ("feast", Loc.GetString(kept.Name)));

        return Loc.GetString("wg-cathedral-dissenter-tells-rises", ("minutes", minutes));
    }

    /// <summary>Which way something is, in a word.</summary>
    private string Side(Vector2 off) => Loc.GetString("wg-cathedral-side", ("side", off.ToWorldAngle().GetDir().ToString()));
}
