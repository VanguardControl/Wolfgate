using System.Linq;
using Content.Server._WG.Encounters.Components;
using Content.Server.GameTicking;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Blueprints;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Access;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Blueprints;

/// <summary>
/// Technology for points while hunts are on, and what it costs: less as the round goes on or as others buy it, and less for a
/// faction with few members online.
/// </summary>
public sealed partial class WGBlueprintSystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private WGBlueprintTallySystem _tally = default!;

    /// <summary>
    /// The faction (<see cref="WGCompanyFamily"/>) each faction discipline belongs to. A server's factions are those of the
    /// disciplines it supports, so the one USSP and Viper share counts both, and an ordinary ship's has none.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> DisciplineFactions = new Dictionary<string, string>
    {
        ["TsfmcWeaponry"] = "TSF",
        ["TsfmcGear"] = "TSF",
        ["TsfmcEquipment"] = "TSF",
        ["TsfmcShipyard"] = "TSF",
        ["RogueWeaponry"] = "PDV",
        ["RogueGear"] = "PDV",
        ["RogueEquipment"] = "PDV",
        ["RogueShipyard"] = "PDV",
        ["Ussp"] = "USSP",
        ["ViperGroup"] = "TheViperGroup",
        ["Mieyo"] = "MMC",
        ["WGAsf"] = "WGAsf",
    };

    /// <summary>
    /// The access that says somebody belongs to a faction. Spending its server's points needs it, whatever the console asks
    /// for, as anybody can build a console on a station and set its access.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, ProtoId<AccessLevelPrototype>> FactionAccess = new Dictionary<string, ProtoId<AccessLevelPrototype>>
    {
        ["TSF"] = "Tsfmc",
        ["PDV"] = "PDV",
        ["USSP"] = "USSP",
        ["TheViperGroup"] = "Viper",
        ["MMC"] = "Mieyo",
        ["WGAsf"] = "WGAsf",
    };

    /// <summary>How often the members online are counted, and open consoles are sent the prices of that minute.</summary>
    private static readonly TimeSpan CrewInterval = TimeSpan.FromMinutes(1);
    private TimeSpan _nextCrewCount;

    /// <summary>Members online by faction, a count a minute, for as long as they matter.</summary>
    private readonly Queue<(TimeSpan At, Dictionary<string, int> Members)> _crews = new();

    /// <summary>The ships and stations that have bought each technology this round.</summary>
    private readonly Dictionary<string, HashSet<EntityUid>> _buyers = new();

    /// <summary>
    /// What each server charges, kept until something changes it: a purchase, a setting, the mode or the next count of crews.
    /// What the window shows is therefore what is paid.
    /// </summary>
    private readonly Dictionary<EntityUid, ServerPrices> _prices = new();

    /// <summary>A server's crew and the prices of all it could ever buy, whether it knows it already or not.</summary>
    private sealed record ServerPrices(int? Crew, float CrewShare, Dictionary<string, WGTechnologyPriceState> Prices);

    private void InitializePrices()
    {
        SubscribeLocalEvent<WGBlueprintLocatorComponent, WGBlueprintBuyMessage>(OnBuy);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => ResetPrices());
        Subs.CVar(_cfg, WGBlueprintCVars.PriceDropStart, _ => ChangePrices());
        Subs.CVar(_cfg, WGBlueprintCVars.PriceDropEnd, _ => ChangePrices());
        Subs.CVar(_cfg, WGBlueprintCVars.PriceRoundLowest, _ => ChangePrices());
        Subs.CVar(_cfg, WGBlueprintCVars.PriceBuyerCut, _ => ChangePrices());
        Subs.CVar(_cfg, WGBlueprintCVars.PriceBuyersLowest, _ => ChangePrices());
        Subs.CVar(_cfg, WGBlueprintCVars.PriceLowest, _ => ChangePrices());
        Subs.CVar(_cfg, WGBlueprintCVars.CrewSmall, _ => ChangePrices());
        Subs.CVar(_cfg, WGBlueprintCVars.CrewFull, _ => ChangePrices());
        Subs.CVar(_cfg, WGBlueprintCVars.CrewLowest, _ => ChangePrices());
    }

    /// <summary>Works all prices out again and shows them.</summary>
    private void ChangePrices()
    {
        _prices.Clear();
        UpdateOpenConsoles();
    }

    /// <summary>Forgets who has bought what and who was online, as a new round does.</summary>
    public void ResetPrices()
    {
        _prices.Clear();
        _buyers.Clear();
        _crews.Clear();
        _nextCrewCount = TimeSpan.Zero;
    }

    #region Crews

    private void UpdateCrews()
    {
        if (_timing.CurTime < _nextCrewCount)
            return;

        _nextCrewCount = _timing.CurTime + CrewInterval;
        CountCrews();
        if (_research.WGHunting)
            UpdateOpenConsoles();
    }

    /// <summary>Counts the players in the round by the faction of the character they play.</summary>
    public void CountCrews()
    {
        _prices.Clear();
        var members = new Dictionary<string, int>();
        foreach (var session in _players.Sessions)
        {
            if (session.Status != SessionStatus.InGame || !TryComp<CompanyComponent>(session.AttachedEntity, out var company))
                continue;

            var faction = WGCompanyFamily.Of(company.CompanyName.Id);
            if (faction.Length > 0)
                members[faction] = members.GetValueOrDefault(faction) + 1;
        }

        _crews.Enqueue((_timing.CurTime, members));
        var since = _timing.CurTime - TimeSpan.FromMinutes(_cfg.GetCVar(WGBlueprintCVars.CrewMinutes));
        while (_crews.Count > 1 && _crews.Peek().At < since)
        {
            _crews.Dequeue();
        }
    }

    /// <summary>The factions a research server belongs to; none for an ordinary one.</summary>
    private HashSet<string> FactionsOf(EntityUid server)
    {
        var factions = new HashSet<string>();
        if (!TryComp<TechnologyDatabaseComponent>(server, out var db))
            return factions;

        var supported = db.SupportedDisciplines;
        foreach (var discipline in supported)
        {
            if (DisciplineFactions.TryGetValue(discipline, out var faction))
                factions.Add(faction);
        }

        return factions;
    }

    /// <summary>Whether a server is a faction's and stands on its station, not aboard a ship.</summary>
    public bool IsFactionStation(EntityUid server)
    {
        return FactionsOf(server).Count > 0
            && !(Transform(server).GridUid is { } grid && (HasComp<ShuttleDeedComponent>(grid) || HasComp<WGEncounterGridComponent>(grid)));
    }

    /// <summary>The most members a server's faction had online at once lately; null for a server of no faction.</summary>
    public int? CrewOf(EntityUid server) => PricesOf(server).Crew;

    /// <summary>The share of prices and fees a server's crew pays, and of guards it meets: less than 1 only for a small faction.</summary>
    public float CrewShare(EntityUid server) => PricesOf(server).CrewShare;

    private int? HighestCrew(EntityUid server)
    {
        var factions = FactionsOf(server);
        if (factions.Count == 0)
            return null;

        if (_crews.Count == 0)
            CountCrews();

        return _crews.Max(count => factions.Sum(faction => count.Members.GetValueOrDefault(faction)));
    }

    #endregion

    #region Prices

    /// <summary>What a technology costs at a server now. With hunts off that is always its list price.</summary>
    public int Price(EntityUid server, TechnologyPrototype technology)
    {
        return _research.WGHunting && PricesOf(server).Prices.TryGetValue(technology.ID, out var price) ? price.Price : technology.Cost;
    }

    /// <summary>A server's prices as they are kept, or worked out now if nothing is.</summary>
    private ServerPrices PricesOf(EntityUid server)
    {
        if (_prices.TryGetValue(server, out var kept))
            return kept;

        // Counts the crews if that hasn't been done, which forgets all prices, so it comes first.
        var crew = HighestCrew(server);
        var crewShare = crew is { } members
            ? WGBlueprintRules.CrewShare(members, _cfg.GetCVar(WGBlueprintCVars.CrewSmall), _cfg.GetCVar(WGBlueprintCVars.CrewFull), _cfg.GetCVar(WGBlueprintCVars.CrewLowest))
            : 1f;
        var round = WGBlueprintRules.RoundShare((float) _ticker.RoundDuration().TotalMinutes, _cfg.GetCVar(WGBlueprintCVars.PriceDropStart),
            _cfg.GetCVar(WGBlueprintCVars.PriceDropEnd), _cfg.GetCVar(WGBlueprintCVars.PriceRoundLowest));

        var prices = new Dictionary<string, WGTechnologyPriceState>();
        if (TryComp<TechnologyDatabaseComponent>(server, out var db))
        {
            var supported = db.SupportedDisciplines;
            foreach (var technology in _proto.EnumeratePrototypes<TechnologyPrototype>())
            {
                if (_research.WGIsForSale(technology) && supported.Contains(technology.Discipline))
                    prices[technology.ID] = PriceState(server, technology, round, crewShare);
            }
        }

        return _prices[server] = new ServerPrices(crew, crewShare, prices);
    }

    /// <summary>The one place a price is worked out.</summary>
    private WGTechnologyPriceState PriceState(EntityUid server, TechnologyPrototype technology, float round, float crewShare)
    {
        var others = OtherBuyers(server, technology.ID);
        var buyers = WGBlueprintRules.BuyersShare(others, _cfg.GetCVar(WGBlueprintCVars.PriceBuyerCut), _cfg.GetCVar(WGBlueprintCVars.PriceBuyersLowest));
        var price = WGBlueprintRules.Price(technology.Cost, round, buyers, crewShare, _cfg.GetCVar(WGBlueprintCVars.PriceLowest));

        var cuts = WGPriceCut.None;
        if (buyers < 1f && buyers <= round)
            cuts |= WGPriceCut.Buyers;
        else if (round < 1f)
            cuts |= WGPriceCut.Round;
        if (crewShare < 1f)
            cuts |= WGPriceCut.Crew;

        return new WGTechnologyPriceState(technology.ID, price, technology.Cost, others, cuts);
    }

    /// <summary>The prices of the technology for sale that a server doesn't know, whether it is ready for it or not.</summary>
    private List<WGTechnologyPriceState> PricesAt(EntityUid server, TechnologyDatabaseComponent db)
    {
        var known = db.UnlockedTechnologies;
        return PricesOf(server).Prices.Values.Where(price => !known.Contains(price.Id)).ToList();
    }

    /// <summary>Who buys for a server: its ship or station, so a second server aboard is no other buyer.</summary>
    private EntityUid BuyerOf(EntityUid server)
    {
        return Transform(server).GridUid ?? server;
    }

    private int OtherBuyers(EntityUid server, string technology)
    {
        if (!_buyers.TryGetValue(technology, out var buyers))
            return 0;

        return buyers.Count - (buyers.Contains(BuyerOf(server)) ? 1 : 0);
    }

    /// <summary>Notes that a server's ship or station has bought a technology, which makes it cheaper for all others.</summary>
    public void RecordPurchase(EntityUid server, TechnologyPrototype technology, int price)
    {
        _tally.CountPurchase(server, technology.ID, price);
        if (!_buyers.TryGetValue(technology.ID, out var buyers))
            _buyers[technology.ID] = buyers = new HashSet<EntityUid>();

        buyers.Add(BuyerOf(server));
        _prices.Clear();
    }

    #endregion

    #region Buying

    private void OnBuy(Entity<WGBlueprintLocatorComponent> ent, ref WGBlueprintBuyMessage args)
    {
        var user = args.Actor;
        if (HasAccessSet(ent, out _) && !_access.IsAllowed(user, ent))
        {
            Refuse(ent, user, "research-console-no-access-popup");
            return;
        }

        if (!TryBuy(ent, user, args.Technology, args.Price, out var error))
            Refuse(ent, user, error);
    }

    /// <summary>
    /// Buys a technology with the points of the console's server, unless it costs more than <paramref name="most"/> by now;
    /// error is a loc id.
    /// </summary>
    public bool TryBuy(Entity<WGBlueprintLocatorComponent> ent, EntityUid user, string id, int most, out string error)
    {
        error = string.Empty;
        if (!_research.WGHunting)
        {
            error = "wg-blueprint-locator-off";
            return false;
        }

        if (!_power.IsPowered(ent))
        {
            error = "wg-blueprint-decode-unpowered";
            return false;
        }

        if (!TryGetDatabase(ent, out var server, out var db) || !TryComp<ResearchServerComponent>(server, out var research))
        {
            error = "wg-blueprint-locator-unlinked";
            return false;
        }

        if (SpendRefusal(user, ent, server) is { } refusal)
        {
            error = refusal;
            return false;
        }

        var known = db.UnlockedTechnologies;
        var supported = db.SupportedDisciplines;
        if (!_proto.TryIndex<TechnologyPrototype>(id, out var technology) || !_research.WGIsForSale(technology)
            || known.Contains(id) || !supported.Contains(technology.Discipline))
        {
            error = "wg-codex-buy-invalid";
            return false;
        }

        if (technology.TechnologyPrerequisites.Any(need => !known.Contains(need)))
        {
            error = "wg-codex-buy-prerequisites";
            return false;
        }

        var price = Price(server, technology);
        if (price > most)
        {
            error = "wg-codex-buy-dearer";
            UpdateUi(ent);
            return false;
        }

        if (price > research.Points)
        {
            error = "wg-codex-buy-no-points";
            return false;
        }

        _research.SyncClientWithServer(ent);
        if (!_research.UnlockTechnology(ent, technology, user))
        {
            error = "wg-codex-buy-invalid";
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-codex-bought", ("technology", Loc.GetString(technology.Name))), ent, user);
        _adminLog.Add(LogType.WGBlueprints, LogImpact.Medium,
            $"{ToPrettyString(user):player} bought {technology.ID} for {price} points (list price {technology.Cost}) at {ToPrettyString(ent)} for server {ToPrettyString(server)}, which has {research.Points} left");
        // It is cheaper for everybody else now.
        UpdateOpenConsoles();
        return true;
    }

    #endregion
}
