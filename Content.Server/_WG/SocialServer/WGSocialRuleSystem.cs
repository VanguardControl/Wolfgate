using System.Linq;
using Content.Server._NF.GameRule;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Server.Station.Systems;
using Content.Shared._Mono.Shipyard;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.SocialServer;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.GameTicking.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.SocialServer;

/// <summary>
/// Runs the social server's round: fits out the hub as it loads, puts the rule's places round it and keeps its shipyards
/// and cargo consoles to what the rule sells.
/// </summary>
public sealed partial class WGSocialRuleSystem : GameRuleSystem<WGSocialRuleComponent>
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private PointOfInterestSystem _poi = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PostGameMapLoad>(OnMapLoaded, before: [typeof(StationSystem)]);
        SubscribeLocalEvent<AttemptShipyardShuttlePurchaseEvent>(OnPurchase);
        SubscribeLocalEvent<CargoOrderConsoleComponent, ComponentStartup>(OnCargoConsole);
    }

    /// <summary>Whether a ship may be sold: any may while the rule isn't running.</summary>
    public bool Sells(ProtoId<VesselPrototype> vessel)
    {
        var rules = QueryActiveRules();
        while (rules.MoveNext(out _, out _, out var rule, out _))
        {
            if (!rule.Ships.Contains(vessel))
                return false;
        }

        return true;
    }

    /// <summary>Before the station is made, so the grid is there for it to take.</summary>
    private void OnMapLoaded(PostGameMapLoad args)
    {
        if (!_proto.TryIndex<WGSocialHubPrototype>(args.GameMap.ID, out var hub) || args.Grids.Count == 0)
            return;

        var grid = args.Grids[0];
        EntityManager.AddComponents(grid, hub.Components);
        EnsureComp<WGSocialHubComponent>(grid).MapPath = args.GameMap.MapPath;

        foreach (var fitting in hub.Fittings)
        {
            foreach (var tile in fitting.Tiles)
            {
                SpawnAttachedTo(fitting.Proto, new EntityCoordinates(grid, tile.X + 0.5f, tile.Y + 0.5f),
                    rotation: fitting.Facing.ToAngle());
            }
        }
    }

    protected override void Started(EntityUid uid, WGSocialRuleComponent component, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, component, gameRule, args);

        var places = component.Places.Select(id => _proto.Index(id)).ToList();
        var hubs = AllEntityQuery<WGSocialHubComponent>();
        while (hubs.MoveNext(out _, out var hub))
        {
            places.RemoveAll(place => place.GridPath == hub.MapPath);
        }

        _poi.GenerateRequireds(GameTicker.DefaultMap, places, out _);

        var consoles = AllEntityQuery<CargoOrderConsoleComponent>();
        while (consoles.MoveNext(out var console, out _))
        {
            TrimCargo(console, component);
        }
    }

    /// <summary>Lets the cargo consoles sell everything again, less what a rule still running leaves out.</summary>
    protected override void Ended(EntityUid uid, WGSocialRuleComponent component, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        base.Ended(uid, component, gameRule, args);

        var consoles = AllEntityQuery<CargoOrderConsoleComponent>();
        while (consoles.MoveNext(out var console, out _))
        {
            RemComp<WGSocialCargoComponent>(console);
            TrimCargo(console);
        }
    }

    /// <summary>A console built or loaded after the rule started.</summary>
    private void OnCargoConsole(Entity<CargoOrderConsoleComponent> ent, ref ComponentStartup args)
    {
        TrimCargo(ent);
    }

    /// <summary>Applies every active rule to a console.</summary>
    private void TrimCargo(EntityUid console)
    {
        var rules = QueryActiveRules();
        while (rules.MoveNext(out _, out _, out var rule, out _))
        {
            TrimCargo(console, rule);
        }
    }

    private void TrimCargo(EntityUid console, WGSocialRuleComponent rule)
    {
        var cargo = EnsureComp<WGSocialCargoComponent>(console);
        cargo.Unsold = _proto.EnumeratePrototypes<CargoProductPrototype>()
            .Where(good => rule.UnsoldCategories.Contains(good.Category) || rule.UnsoldGoods.Contains(good.ID))
            .Select(good => new ProtoId<CargoProductPrototype>(good.ID))
            .ToHashSet();
        Dirty(console, cargo);
    }

    /// <summary>Ships bought other than from a console's list, such as a crew's ship set up in the lobby.</summary>
    private void OnPurchase(ref AttemptShipyardShuttlePurchaseEvent args)
    {
        if (args.Cancelled || Sells(args.Vessel.ID))
            return;

        args.CancelReason = "wg-social-ship-not-sold";
        args.Cancel();
    }
}
