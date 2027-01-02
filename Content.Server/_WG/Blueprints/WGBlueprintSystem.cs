using System.Linq;
using Content.Server._NF.Bank;
using Content.Server._WG.BankLedger;
using Content.Server._WG.Contracts;
using Content.Server._WG.Encounters;
using Content.Server._WG.PlanetPois;
using Content.Server.Parallax;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Systems;
using Content.Server.Salvage;
using Content.Server.Storage.EntitySystems;
using Content.Shared._WG.Blueprints;
using Content.Shared.Access.Systems;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Popups;
using Content.Shared.Research.Components;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Shared.Cargo.Components;
using Content.Shared.Hands;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Blueprints;

/// <summary>
/// The Blueprint Artifact System: the locator lists patterns and starts hunts, hunts hide shards on worlds and derelicts,
/// the research console decodes shards into Constructs and a Construct unlocks its pattern on the console's research server.
/// </summary>
public sealed partial class WGBlueprintSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private BankSystem _bank = default!;
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private EntityStorageSystem _entityStorage = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private ResearchSystem _research = default!;
    [Dependency] private SalvageSystem _salvage = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGBankLedgerSystem _ledger = default!;
    [Dependency] private WGContractSystem _contracts = default!;
    [Dependency] private WGPlanetPoiSystem _pois = default!;

    /// <summary>How often running hunts, their derelicts and owed refunds are looked at.</summary>
    private static readonly TimeSpan TendInterval = TimeSpan.FromSeconds(5);
    private TimeSpan _nextTend;

    private static readonly string DefaultServerName = new ResearchServerComponent().ServerName;

    /// <summary>Open locators whose server's points changed; sent together at most once a second.</summary>
    private readonly HashSet<EntityUid> _pointsDirty = new();
    private static readonly TimeSpan PointsResendInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextPointsResend;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime >= _nextPointsResend)
        {
            _nextPointsResend = _timing.CurTime + PointsResendInterval;
            // An array is linked, powered or taken apart in many ways, so what the consoles show is compared instead.
            UpdateArrays();
            foreach (var uid in _pointsDirty)
            {
                if (TryComp<WGBlueprintLocatorComponent>(uid, out var locator) && _ui.IsUiOpen(uid, WGBlueprintLocatorUiKey.Key))
                    UpdateUi((uid, locator));
            }

            _pointsDirty.Clear();
        }

        if (_timing.CurTime < _nextTend)
            return;

        _nextTend = _timing.CurTime + TendInterval;
        UpdateCrews();
        UpdateMode();
        PayRefunds();
        TendDerelicts();
        if (!_research.WGHunting)
            return;

        TendHunts();
        var grounds = AllEntityQuery<WGPlanetPoiComponent>();
        while (grounds.MoveNext(out var ground, out var record))
        {
            if (record.NetworkReady && record.PendingCamps.Count == 0)
                MarkHidingPlaces(ground);
        }

        if (_timing.CurTime < _nextBasics)
            return;

        _nextBasics = _timing.CurTime + BasicsInterval;
        GrantBasics();
    }

    public override void Initialize()
    {
        SubscribeLocalEvent<WGBlueprintLocatorComponent, BoundUIOpenedEvent>(OnLocatorOpened);
        SubscribeLocalEvent<WGBlueprintLocatorComponent, WGBlueprintViewRequestMessage>(OnViewRequested);
        SubscribeLocalEvent<WGBlueprintLocatorComponent, WGBlueprintLocateMessage>(OnLocate);
        SubscribeLocalEvent<WGBlueprintLocatorComponent, WGBlueprintAbandonMessage>(OnAbandon);
        SubscribeLocalEvent<WGBlueprintLocatorComponent, ResearchServerPointsChangedEvent>(OnPointsChanged);
        SubscribeLocalEvent<WGBlueprintLocatorComponent, ResearchRegistrationChangedEvent>(OnResearchChanged);
        SubscribeLocalEvent<WGBlueprintLocatorComponent, TechnologyDatabaseModifiedEvent>(OnResearchChanged);
        SubscribeLocalEvent<WGBlueprintLocatorComponent, WGBlueprintDecodeDoAfterEvent>(OnDecoded);
        SubscribeLocalEvent<WGBlueprintLocatorComponent, InteractUsingEvent>(OnLocatorInteractUsing);
        SubscribeLocalEvent<WGBlueprintServerComponent, ComponentShutdown>(OnServerShutdown);
        SubscribeLocalEvent<WGEncounterShipSpawnedEvent>(OnShipSpawned);
        SubscribeLocalEvent<WGCharacterRenamedEvent>(OnCharacterRenamed);
        SubscribeLocalEvent<WGCharacterDeletedEvent>(OnCharacterDeleted);

        SubscribeLocalEvent<WGBlueprintShardComponent, EntityTerminatingEvent>(OnShardTerminating);
        SubscribeLocalEvent<WGBlueprintShardComponent, GotEquippedHandEvent>(OnShardTaken);
        SubscribeLocalEvent<WGBlueprintShardComponent, ExaminedEvent>(OnShardExamined);
        SubscribeLocalEvent<WGBlueprintConstructComponent, ExaminedEvent>(OnConstructExamined);
        InitializeMode();
        InitializePrices();
    }

    private void OnLocatorOpened(Entity<WGBlueprintLocatorComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is WGBlueprintLocatorUiKey)
            UpdateUi(ent);
    }

    /// <summary>A window that has just opened on its client asks for what it alone is told, which may have come too early.</summary>
    private void OnViewRequested(Entity<WGBlueprintLocatorComponent> ent, ref WGBlueprintViewRequestMessage args)
    {
        _ui.ServerSendUiMessage(ent.Owner, WGBlueprintLocatorUiKey.Key, ViewOf(ent, args.Actor), args.Actor);
    }

    /// <summary>Points can change every tick under active science, so their resend waits for <see cref="Update"/>.</summary>
    private void OnPointsChanged(Entity<WGBlueprintLocatorComponent> ent, ref ResearchServerPointsChangedEvent args)
    {
        if (_ui.IsUiOpen(ent.Owner, WGBlueprintLocatorUiKey.Key))
            _pointsDirty.Add(ent);
    }

    private void OnResearchChanged<T>(Entity<WGBlueprintLocatorComponent> ent, ref T args)
    {
        if (_ui.IsUiOpen(ent.Owner, WGBlueprintLocatorUiKey.Key))
            UpdateUi(ent);
    }

    /// <summary>
    /// Whether every prerequisite of the pattern's technology is known, or among those a request asks for beside it; a relic
    /// pattern has none.
    /// </summary>
    public bool PrerequisitesKnown(EntityUid locator, WGBlueprintPatternPrototype pattern, List<WGBlueprintPatternPrototype>? request = null)
    {
        if (pattern.Technology is not { } techId || !_proto.TryIndex(techId, out var tech))
            return true;

        if (!TryGetDatabase(locator, out _, out var db))
            return false;

        var techs = db.UnlockedTechnologies;
        return tech.TechnologyPrerequisites.All(p => techs.Contains(p) || request?.Any(other => other.Technology?.Id == p.Id) == true);
    }

    /// <summary>Whether the locator's server already holds the pattern's technology and every recipe.</summary>
    public bool IsOwned(EntityUid locator, WGBlueprintPatternPrototype pattern)
    {
        if (!TryGetDatabase(locator, out _, out var db))
            return false;

        var techs = db.UnlockedTechnologies;
        if (pattern.Technology is { } tech && !techs.Contains(tech))
            return false;

        var unlocked = db.UnlockedRecipes;
        foreach (var recipe in pattern.Recipes)
        {
            if (!unlocked.Contains(recipe))
                return false;
        }

        return true;
    }

    private bool TryGetDatabase(EntityUid locator, out EntityUid server, out TechnologyDatabaseComponent db)
    {
        server = default;
        db = default!;
        // A server asked about itself.
        if (HasComp<ResearchServerComponent>(locator) && TryComp<TechnologyDatabaseComponent>(locator, out var own))
        {
            server = locator;
            db = own;
            return true;
        }

        if (!_research.TryGetClientServer(locator, out var serverUid, out _)
            || !TryComp<TechnologyDatabaseComponent>(serverUid, out var found))
            return false;

        server = serverUid.Value;
        db = found;
        return true;
    }

    /// <summary>Sends every open console of a server its state, as they all show the same hunt.</summary>
    private void UpdateConsoles(EntityUid server)
    {
        if (TerminatingOrDeleted(server) || !TryComp<ResearchServerComponent>(server, out var comp))
            return;

        foreach (var client in comp.Clients)
        {
            if (TryComp<WGBlueprintLocatorComponent>(client, out var locator) && _ui.IsUiOpen(client, WGBlueprintLocatorUiKey.Key))
                UpdateUi((client, locator));
        }
    }

    /// <summary>Sends every open console its state.</summary>
    private void UpdateOpenConsoles()
    {
        var query = AllEntityQuery<WGBlueprintLocatorComponent>();
        while (query.MoveNext(out var uid, out var locator))
        {
            if (_ui.IsUiOpen(uid, WGBlueprintLocatorUiKey.Key))
                UpdateUi((uid, locator));
        }
    }

    /// <summary>The same for the other servers aboard a grid, as they share the wait after a hunt.</summary>
    private void UpdateOtherConsoles(EntityUid grid, EntityUid server)
    {
        var query = AllEntityQuery<ResearchServerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (uid != server && xform.GridUid == grid)
                UpdateConsoles(uid);
        }
    }

    /// <summary>
    /// Sends a console's window what everybody may see, and each viewer what only they may. The state goes to every client near
    /// the console, so where a hunt is and whose is never in it.
    /// </summary>
    public void UpdateUi(Entity<WGBlueprintLocatorComponent> ent)
    {
        var state = new WGBlueprintLocatorState
        {
            MaxPatterns = ent.Comp.MaxPatterns,
            FullFees = new[] { Fee(1), Fee(2), Fee(3) },
        };

        var crewShare = TryGetDatabase(ent, out var payer, out _) ? CrewShare(payer) : 1f;
        state.Fees = state.FullFees.Select(fee => WGBlueprintRules.Reduced(fee, crewShare)).ToArray();
        state.PointsLimits = state.Fees.Select((fee, tier) => PointsLimit(tier + 1, fee)).ToArray();

        foreach (var pattern in _proto.EnumeratePrototypes<WGBlueprintPatternPrototype>().OrderBy(p => p.Tier).ThenBy(p => p.ID))
        {
            if (Fits(ent, pattern))
                state.Patterns.Add(new WGBlueprintPatternState(pattern.ID, IsOwned(ent, pattern), PrerequisitesKnown(ent, pattern)));
        }

        if (TryGetDatabase(ent, out var server, out var db) && TryComp<ResearchServerComponent>(server, out var research))
        {
            state.Linked = true;
            // Hardly any server is given a name of its own; its machine's says more than the default.
            state.ServerName = research.ServerName == DefaultServerName ? Name(server) : research.ServerName;
            state.Points = Math.Max(0, research.Points);
            state.PointsUsable = PointsUsable(ent, server);
            state.NextHunt = NextHunt(server);
            if (TryComp<WGBlueprintServerComponent>(server, out var last) && last.LastHunt is { } ended)
            {
                state.HuntId = ended.Id;
                state.Outcome = Loc.GetString("wg-blueprint-hunt-ended-shared");
            }

            state.Arrays = ServerArrays(server);
            var techs = db.UnlockedTechnologies;
            var supported = db.SupportedDisciplines;
            state.Known.UnionWith(techs);
            state.Disciplines.AddRange(supported);
            state.Prices = PricesAt(server, db);
            state.Crew = CrewOf(server);
        }

        if (TryGetHunt(ent, out _, out var hunt))
        {
            state.HuntId = hunt.Id;
            state.Hunt = HuntState(hunt);
        }

        _ui.SetUiState(ent.Owner, WGBlueprintLocatorUiKey.Key, state);
        foreach (var viewer in _ui.GetActors(ent.Owner, WGBlueprintLocatorUiKey.Key).ToList())
        {
            _ui.ServerSendUiMessage(ent.Owner, WGBlueprintLocatorUiKey.Key, ViewOf(ent, viewer), viewer);
        }
    }

    /// <summary>What everybody at a console sees of a hunt: that it runs, for what and until when.</summary>
    private WGBlueprintHuntState HuntState(WGBlueprintHunt hunt)
    {
        return new WGBlueprintHuntState
        {
            Tier = hunt.Tier,
            Patterns = hunt.Patterns.Select(p => p.Id).ToList(),
            Until = hunt.SiteReleased ? ReturnBy(hunt) : hunt.EndsAt ?? hunt.ArriveBy,
            Arrived = hunt.EndsAt != null,
            Found = hunt.SiteReleased,
        };
    }

    /// <summary>What one viewer is told beyond the console's state: where the hunt is, how the last ended, and if they may spend points.</summary>
    public WGBlueprintViewMessage ViewOf(Entity<WGBlueprintLocatorComponent> ent, EntityUid viewer)
    {
        if (!TryGetDatabase(ent, out var server, out _))
            return new WGBlueprintViewMessage(0, null, null, null);

        var refusal = SpendRefusal(viewer, ent, server);
        var record = CompOrNull<WGBlueprintServerComponent>(server);
        if (record?.Hunt is not { } hunt)
        {
            var outcome = record?.LastHunt is { } ended && ShowsPlace(viewer, ent, ended) ? record.Outcome : null;
            return new WGBlueprintViewMessage(record?.LastHunt?.Id ?? 0, null, outcome, refusal);
        }

        if (!ShowsPlace(viewer, ent, hunt))
            return new WGBlueprintViewMessage(hunt.Id, null, null, refusal);

        var place = HuntState(hunt);
        place.ShowsPlace = true;
        place.Site = hunt.Site;
        place.World = hunt.World;
        place.InSpace = hunt.SiteIndex < 0;
        place.Position = hunt.Position.Position.Floored();
        place.Remaining = hunt.Shards.Count + hunt.Pending.Count;
        place.Payer = hunt.PayerName;
        place.Area = hunt.SiteReleased ? null : hunt.Area;
        place.RuledOut = RuledOut(hunt, ServerArrays(server));
        place.SignalAt = hunt.SignalAt;
        place.SignalledAt = hunt.SignalledAt;
        return new WGBlueprintViewMessage(hunt.Id, place, null, refusal);
    }

    private void OnLocatorInteractUsing(Entity<WGBlueprintLocatorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!_research.WGHunting)
        {
            if (!HasComp<WGBlueprintConstructComponent>(args.Used) && !HasComp<WGBlueprintShardComponent>(args.Used))
                return;

            args.Handled = true;
            _popup.PopupEntity(Loc.GetString("wg-blueprint-locator-off"), ent, args.User, PopupType.MediumCaution);
            return;
        }

        if (TryComp<WGBlueprintConstructComponent>(args.Used, out var construct))
        {
            args.Handled = true;
            TryInsertConstruct(ent, (args.Used, construct), args.User);
        }
        else if (TryComp<WGBlueprintShardComponent>(args.Used, out var shard))
        {
            args.Handled = true;
            TryStartDecode(ent, (args.Used, shard), args.User);
        }
    }

    /// <summary>Unlocks a Construct's pattern on the locator's server and consumes it.</summary>
    public bool TryInsertConstruct(Entity<WGBlueprintLocatorComponent> ent, Entity<WGBlueprintConstructComponent> construct, EntityUid user)
    {
        // Already used this tick, at another console.
        if (EntityManager.IsQueuedForDeletion(construct) || TerminatingOrDeleted(construct))
            return false;

        if (construct.Comp.Pattern is not { } patternId || !_proto.TryIndex(patternId, out var pattern))
            return false;

        if (!TryGetDatabase(ent, out var server, out _))
        {
            _popup.PopupEntity(Loc.GetString("wg-blueprint-locator-unlinked"), ent, user, PopupType.MediumCaution);
            return false;
        }

        if (IsOwned(ent, pattern))
        {
            _popup.PopupEntity(Loc.GetString("wg-blueprint-construct-owned"), ent, user);
            return false;
        }

        if (!Fits(ent, pattern))
        {
            _popup.PopupEntity(Loc.GetString("wg-blueprint-construct-foreign"), ent, user, PopupType.MediumCaution);
            return false;
        }

        Unlock(server, pattern);
        _tally.CountUnlock(pattern.ID);
        QueueDel(construct);
        _popup.PopupEntity(Loc.GetString("wg-blueprint-construct-unlocked", ("pattern", Loc.GetString(pattern.Name))), ent, user);
        _adminLog.Add(LogType.WGBlueprints, LogImpact.Medium,
            $"{ToPrettyString(user):player} unlocked pattern {pattern.ID} at {ToPrettyString(ent)} for server {ToPrettyString(server)}");
        UpdateConsoles(server);
        return true;
    }

    /// <summary>
    /// Whether the locator's server can use the pattern: a technology's pattern needs one of its disciplines, so a
    /// faction's technology is only hunted from that faction's servers.
    /// </summary>
    public bool Fits(EntityUid locator, WGBlueprintPatternPrototype pattern)
    {
        if (pattern.Technology is not { } techId || !_proto.TryIndex(techId, out var tech))
            return true;

        if (!TryGetDatabase(locator, out _, out var db))
            return false;

        var supported = db.SupportedDisciplines;
        foreach (var discipline in tech.GetAllDisciplines())
        {
            if (supported.Contains(discipline))
                return true;
        }

        return false;
    }

    /// <summary>Adds the pattern's technology and every recipe to the server's database.</summary>
    public void Unlock(EntityUid server, WGBlueprintPatternPrototype pattern)
    {
        if (pattern.Technology is { } tech && _proto.TryIndex(tech, out var technology))
        {
            _research.AddTechnology(server, technology);
            _research.UpdateTechnologyCards(server);
        }

        foreach (var recipe in pattern.Recipes)
        {
            _research.AddLatheRecipe(server, recipe);
        }
    }

    private void OnShardTaken(Entity<WGBlueprintShardComponent> ent, ref GotEquippedHandEvent args)
    {
        if (ent.Comp.Holder == args.User)
            return;

        var first = ent.Comp.Holder == null;
        ent.Comp.Holder = args.User;
        _adminLog.Add(LogType.WGBlueprints, LogImpact.Low,
            $"{ToPrettyString(args.User):player} {(first ? "found" : "took")} the shard {ToPrettyString(ent)} of pattern {ent.Comp.Pattern}");
    }

    private void OnShardExamined(Entity<WGBlueprintShardComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Pattern is { } id && _proto.TryIndex(id, out var pattern))
            args.PushMarkup(Loc.GetString("wg-blueprint-shard-examine", ("pattern", Loc.GetString(pattern.Name)), ("tier", pattern.Tier)));
    }

    private void OnConstructExamined(Entity<WGBlueprintConstructComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Pattern is { } id && _proto.TryIndex(id, out var pattern))
            args.PushMarkup(Loc.GetString("wg-blueprint-construct-examine", ("pattern", Loc.GetString(pattern.Name))));
    }

    /// <summary>
    /// Makes a shard or Construct item for a pattern and names it after the pattern. It sells for less than its share of a
    /// full request's fee, so using it or trading it to another crew is worth more.
    /// </summary>
    public EntityUid SpawnFor(EntProtoId proto, WGBlueprintPatternPrototype pattern, EntityCoordinates coords, string nameKey)
    {
        var uid = SpawnAttachedTo(proto, coords);
        var price = 0;
        if (TryComp<WGBlueprintShardComponent>(uid, out var shard))
        {
            shard.Pattern = pattern.ID;
            price = WGBlueprintRules.ShardPrice(Fee(pattern.Tier));
        }

        if (TryComp<WGBlueprintConstructComponent>(uid, out var construct))
        {
            construct.Pattern = pattern.ID;
            price = WGBlueprintRules.ConstructPrice(Fee(pattern.Tier));
        }

        EnsureComp<StaticPriceComponent>(uid).Price = price;

        _meta.SetEntityName(uid, Loc.GetString(nameKey, ("pattern", Loc.GetString(pattern.Name))));
        return uid;
    }

    /// <summary>Starts reading a shard at the console; the user holds it until it is sealed into a Construct.</summary>
    private void TryStartDecode(Entity<WGBlueprintLocatorComponent> ent, Entity<WGBlueprintShardComponent> shard, EntityUid user)
    {
        if (shard.Comp.Pattern is not { } id || !_proto.TryIndex(id, out var pattern))
            return;

        if (!_power.IsPowered(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-blueprint-decode-unpowered"), ent, user);
            return;
        }

        var time = ByTier(ent.Comp.DecodeTimes, pattern.Tier) * WGBlueprintRules.DecodeScale(CountArrays(ent));
        var doAfter = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(time), new WGBlueprintDecodeDoAfterEvent(), ent, ent, shard)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            BreakOnDropItem = true,
        };

        if (_doAfter.TryStartDoAfter(doAfter))
            _popup.PopupEntity(Loc.GetString("wg-blueprint-decode-start"), ent, user);
    }

    private void OnDecoded(Entity<WGBlueprintLocatorComponent> ent, ref WGBlueprintDecodeDoAfterEvent args)
    {
        // A shard decoded at another console in the same tick is only queued for deletion yet.
        if (args.Handled || args.Cancelled || args.Used is not { } used
            || EntityManager.IsQueuedForDeletion(used) || TerminatingOrDeleted(used)
            || !TryComp<WGBlueprintShardComponent>(used, out var shard)
            || shard.Pattern is not { } id || !_proto.TryIndex(id, out var pattern))
            return;

        args.Handled = true;

        // Switched off mid-read, as nothing else at the console works then either.
        if (!_research.WGHunting)
        {
            _popup.PopupEntity(Loc.GetString("wg-blueprint-locator-off"), ent, args.User, PopupType.MediumCaution);
            return;
        }

        // Power lost mid-read: the shard stays a shard.
        if (!_power.IsPowered(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-blueprint-decode-unpowered"), ent, args.User);
            return;
        }

        Decode(ent, (used, shard), pattern, args.User);
        _popup.PopupEntity(Loc.GetString("wg-blueprint-decode-done", ("pattern", Loc.GetString(pattern.Name))), ent, args.User);
    }

    /// <summary>Replaces a shard with its pattern's Construct, handed to the user.</summary>
    public EntityUid Decode(Entity<WGBlueprintLocatorComponent> ent, Entity<WGBlueprintShardComponent> shard, WGBlueprintPatternPrototype pattern, EntityUid? user)
    {
        var construct = SpawnFor(ent.Comp.Construct, pattern, Transform(ent).Coordinates, "wg-blueprint-construct-name");
        QueueDel(shard);
        _adminLog.Add(LogType.WGBlueprints, LogImpact.Low,
            $"{ToPrettyString(user):player} decoded the shard {ToPrettyString(shard)} of pattern {pattern.ID} at {ToPrettyString(ent)} into {ToPrettyString(construct)}");
        if (user != null)
            _hands.PickupOrDrop(user, construct);
        return construct;
    }
}
