using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._NF.CryoSleep;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Shipyard;
using Content.Server.Chat.Managers;
using Content.Server.EUI;
using Content.Server.Ghost;
using Content.Server.Shuttles.Components;
using Content.Shared._NF.Bank;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.ShipAi;
using Content.Shared.Containers;
using Content.Shared.Mind;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Server._WG.ShipAi;

/// <summary>What a station pays an AI for its ship.</summary>
public sealed record WGAiSaleOffer(EntityUid Ship, EntityUid Card, EntityUid Console, string ShipName, string StationName, int Price);

/// <summary>
/// Lets an AI that owns its ship sell it from the helm, docked at a station with a shipyard. The sale is the shipyard's
/// own, with its price, tax and rules. The core goes with the ship, so the sale ends the AI's round.
/// </summary>
public sealed partial class WGAiSellUpSystem : EntitySystem
{
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private GhostSystem _ghost = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private ShipyardSystem _shipyard = default!;
    [Dependency] private WGAiDeedSystem _deeds = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleConsoleComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        // Before the used lot copies the ship.
        SubscribeLocalEvent<ShipSoldEvent>(OnShipSold, before: [typeof(UsedShipMarketSystem)]);
    }

    private void OnGetVerbs(Entity<ShuttleConsoleComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !TryGetOwnShip(args.User, ent, out _, out _) || !TryComp<ActorComponent>(args.User, out var actor))
            return;

        var ai = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-ship-ai-sell-verb"),
            Act = () => _eui.OpenEui(new WGAiSellUpEui(ai, ent, this), actor.PlayerSession),
        });
    }

    /// <summary>The ship an AI owns, when it sits in that ship's core, bolted down, and this is the ship's helm.</summary>
    private bool TryGetOwnShip(EntityUid ai, EntityUid helm, out EntityUid ship, out EntityUid card)
    {
        ship = default;
        if (!_deeds.TryGetCard(ai, out card) || !_deeds.TryGetCore(ai, out var core) || TerminatingOrDeleted(helm) ||
            CompOrNull<ShuttleDeedComponent>(card)?.ShuttleUid is not { } owned || TerminatingOrDeleted(owned))
            return false;

        ship = owned;
        var xform = Transform(core);
        return xform.Anchored && xform.GridUid == ship && Transform(helm).GridUid == ship;
    }

    /// <summary>The name of the ship an AI holds the deed of.</summary>
    public string ShipName(EntityUid ai)
    {
        return _deeds.TryGetCard(ai, out var card) ? _shipyard.GetDeedName(card) ?? string.Empty : string.Empty;
    }

    /// <summary>The best price among the shipyards of the station the ship is docked to that would serve the AI.</summary>
    public bool TryGetOffer(EntityUid ai, EntityUid helm, [NotNullWhen(true)] out WGAiSaleOffer? offer, [NotNullWhen(false)] out string? refusal)
    {
        offer = null;
        refusal = null;
        if (!TryGetOwnShip(ai, helm, out var ship, out var card))
        {
            refusal = Loc.GetString("wg-ship-ai-sell-not-owner");
            return false;
        }

        if (!_shipyard.TryGetAiSaleConsole(ai, card, ship, out var console, out var station, out var price))
        {
            refusal = Loc.GetString("wg-ship-ai-sell-no-shipyard");
            return false;
        }

        offer = new WGAiSaleOffer(ship, card, console, ShipName(ai), Name(station), price);
        return true;
    }

    /// <summary>Sells the ship, pays the AI and ends its round. A refusal leaves everything as it was.</summary>
    public bool TrySell(EntityUid ai, EntityUid helm, out string? refusal)
    {
        // The money goes to the player in the core, so there has to be one.
        if (!TryComp<ActorComponent>(ai, out var actor))
        {
            refusal = Loc.GetString("wg-ship-ai-sell-not-owner");
            return false;
        }

        if (!TryGetOffer(ai, helm, out var offer, out refusal))
            return false;

        var session = actor.PlayerSession;
        if (!_shipyard.TryAiSell(ai, offer.Card, offer.Console, out var paid, out refusal))
        {
            refusal ??= Loc.GetString("wg-ship-ai-sell-refused");
            return false;
        }

        EndRound(ai, offer.Console);
        _chat.DispatchServerMessage(session, Loc.GetString("wg-ship-ai-sell-done", ("ship", offer.ShipName), ("station", offer.StationName),
            ("price", BankSystemExtensions.ToSpesoString(paid))));
        return true;
    }

    /// <summary>The player leaves as they would by cryo, with its shorter wait to respawn, and the AI is gone.</summary>
    private void EndRound(EntityUid ai, EntityUid console)
    {
        if (_mind.TryGetMind(ai, out var mindId, out var mind))
        {
            RaiseLocalEvent(ai, new CryosleepBeforeMindRemovedEvent(console, mind.UserId));
            _ghost.OnGhostAttempt(mindId, false, forced: true, mind: mind);
        }

        QueueDel(ai);
    }

    /// <summary>
    /// A sold ship gets back the brain its core is made with, so the next owner's core can be played: a job AI's stays
    /// empty for good. The AI that sold it waits at the shipyard until it has been paid.
    /// </summary>
    private void OnShipSold(ref ShipSoldEvent args)
    {
        var used = new List<(EntityUid Core, EntityUid Brain)>();
        var cores = EntityQueryEnumerator<StationAiCoreComponent, TransformComponent>();
        while (cores.MoveNext(out var core, out var comp, out var xform))
        {
            if (xform.GridUid == args.Shuttle && _stationAi.TryGetHeld((core, comp), out var brain) && HasComp<WGShipAiBrainComponent>(brain))
                used.Add((core, brain));
        }

        foreach (var (core, brain) in used)
        {
            var seat = _container.GetContainer(core, StationAiCoreComponent.Container);
            if (HasComp<ActorComponent>(brain))
                _container.Remove(brain, seat, force: true, destination: Transform(args.Console).Coordinates);
            else
                Del(brain);

            if (Prototype(core) is { } proto && proto.TryComp<ContainerFillComponent>(out var fill, Factory) &&
                fill.Containers.TryGetValue(StationAiCoreComponent.Container, out var stock) && stock.FirstOrDefault() is { } waiting)
                TrySpawnInContainer(waiting, core, StationAiCoreComponent.Container, out _);
        }
    }
}
