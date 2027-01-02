using System.Linq;
using Content.Server.Power.Components;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.ShipCommand;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Fit everything: several refit lines bought as one crane job (<see cref="WGRefitBundle"/>), at the price the same lines
/// come to one after another. Each machine or wall is one work item that carries its refits in order.
/// </summary>
public sealed partial class WGDrydockSystem
{
    /// <summary>Share of its time limit a fit-everything job is paced to, so the last crane trips still fit in.</summary>
    private const float FitAllPace = 0.95f;

    /// <summary>Most extra units one crane stop does when the job is behind.</summary>
    private const int MaxAlso = 64;

    /// <summary>Seconds the quoted time allows for a trip between units, and at the end for trips that ran longer.</summary>
    private const float QuotedTrip = 3f, QuotedSlack = 5f;

    /// <summary>
    /// Share of the time the yard's power takes to come up that a job loses to it. Power rises evenly, which costs half,
    /// and a crane stands still below its stall ratio, which costs a little more.
    /// </summary>
    private const float RampLoss = 0.55f;

    /// <summary>Time between two quotes for one customer.</summary>
    private static readonly TimeSpan QuoteInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>Each customer's unanswered requests for a quote.</summary>
    private readonly Dictionary<EntityUid, QuoteQueue> _quoteRequests = new();

    /// <summary>One customer's requests, the latest for each berth in each window, oldest first, and when the next answer is due.</summary>
    private sealed class QuoteQueue
    {
        public TimeSpan Due;
        public readonly List<(EntityUid Window, EntityUid Console, Action Answer)> Waiting = new();
    }

    private readonly List<(int Index, float Distance)> _along = new();

    private void InitializeFitAll()
    {
        SubscribeLocalEvent<WGDrydockConsoleComponent, WGDrydockFitAllQuoteRequestMessage>(OnFitAllQuote);
        SubscribeLocalEvent<WGDrydockOperatorComponent, WGDrydockFitAllQuoteRequestMessage>(OnOperatorFitAllQuote);
        SubscribeLocalEvent<WGDrydockTerminalComponent, WGDrydockFitAllQuoteRequestMessage>((uid, _, args) =>
            Forward(uid, args, (console, comp) => RequestFitAllQuote(args.Actor, uid, console, () => QuoteAtBerth(uid, console, comp, args))));
    }

    private void OnFitAllQuote(EntityUid uid, WGDrydockConsoleComponent comp, WGDrydockFitAllQuoteRequestMessage args)
    {
        if (!WalkInLocked(uid, comp, args.Actor))
            RequestFitAllQuote(args.Actor, uid, uid, () => QuoteAtBerth(uid, uid, comp, args));
    }

    private void QuoteAtBerth(EntityUid window, EntityUid console, WGDrydockConsoleComponent comp, WGDrydockFitAllQuoteRequestMessage args)
    {
        if (!TerminatingOrDeleted(window) && !TerminatingOrDeleted(console))
            SendFitAllQuote(window, console, comp, GetBerthedShip(console, comp), args, booked: false);
    }

    /// <summary>
    /// Answers a customer's request for a quote at once, or after a moment if they had one just now. Only the latest
    /// request for a berth in a window is answered, and one at a time, since a quote surveys the whole ship.
    /// </summary>
    internal void RequestFitAllQuote(EntityUid actor, EntityUid window, EntityUid console, Action answer)
    {
        var waiting = _quoteRequests.GetOrNew(actor).Waiting;
        var place = waiting.FindIndex(other => other.Window == window && other.Console == console);
        if (place >= 0)
            waiting[place] = (window, console, answer);
        else
            waiting.Add((window, console, answer));
    }

    private void UpdateFitAllQuotes(TimeSpan curTime)
    {
        if (_quoteRequests.Count == 0)
            return;

        foreach (var (actor, queue) in _quoteRequests.ToArray())
        {
            if (curTime < queue.Due)
                continue;

            if (queue.Waiting.Count == 0 || TerminatingOrDeleted(actor))
            {
                _quoteRequests.Remove(actor);
                continue;
            }

            var answer = queue.Waiting[0].Answer;
            queue.Waiting.RemoveAt(0);
            queue.Due = curTime + QuoteInterval;
            answer();
        }
    }

    private void OnOperatorFitAllQuote(EntityUid uid, WGDrydockOperatorComponent comp, WGDrydockFitAllQuoteRequestMessage args)
    {
        RequestFitAllQuote(args.Actor, uid, uid, () =>
        {
            if (TerminatingOrDeleted(uid))
                return;

            var (ship, helm) = ResolveCaller(comp, args.Actor);
            if (Evaluate(ship, GetBerths(uid)).Pricing is { } slot)
                SendFitAllQuote(helm ?? uid, slot.Console, slot.Comp, ship, args, booked: true);
        });
    }

    /// <summary>Answers a request for a price in the window it came from.</summary>
    private void SendFitAllQuote(EntityUid window, EntityUid console, WGDrydockConsoleComponent comp, EntityUid? ship,
        WGDrydockFitAllQuoteRequestMessage args, bool booked)
    {
        // An answer about another ship than the window shows would be confirmed for the wrong one.
        if (IsForAnother(args, ship))
            return;

        var quote = QuoteFitAll(console, comp, ship, args.Actor, args.Order, booked);
        _ui.ServerSendUiMessage(window, args.UiKey, new WGDrydockFitAllQuoteMessage(quote, args.Berth), args.Actor);
    }

    /// <summary>What an order for several refit lines costs one customer at a console, and how long it should take.</summary>
    public WGDrydockFitAllQuote QuoteFitAll(EntityUid console, WGDrydockConsoleComponent comp, EntityUid? ship, EntityUid actor,
        string order, bool booked)
    {
        var quote = new WGDrydockFitAllQuote { Order = order };
        if (ship is not { } target)
        {
            quote.Denial = Loc.GetString("drydock-console-no-ship");
            return quote;
        }

        if (!WGRefitBundle.TryParse(order, out _, out var picks))
        {
            quote.Denial = Loc.GetString("drydock-console-unknown-refit");
            return quote;
        }

        if (BuildBundleWork(target, comp, picks, out var items) is { } denial)
        {
            quote.Denial = denial;
            return quote;
        }

        var cranes = WorkingCranes(console, comp);
        quote.Seconds = FitAllSeconds(comp, target, cranes, items.Count);
        quote.Lines = LinePrices(console, items);
        if (!booked && TryComp<WGDrydockMaterialPaymentComponent>(console, out var pay))
        {
            AssignMaterials(pay, items, cranes);
            quote.Materials = SumBills(items);
            quote.Parts = SumParts(items);
            return quote;
        }

        quote.Price = CustomerPrice(console, actor, order, items, WorkPrice(console, target, comp, order, items), out _);
        return quote;
    }

    /// <summary>
    /// Lists the work to fit several refit lines, or the reason it can't be sold. A line with nothing left to fit is left
    /// out, and a wall a cheaper plating line will have raised by then goes on to the next one.
    /// </summary>
    private string? BuildBundleWork(EntityUid ship, WGDrydockConsoleComponent comp, List<(string Refit, int Tier)> picks,
        out List<WGDrydockWorkItem> items)
    {
        items = new List<WGDrydockWorkItem>();
        var byTarget = new Dictionary<EntityUid, WGDrydockWorkItem>();
        var walls = new Dictionary<EntityUid, string>();
        var sold = 0;

        // In the console's order, which lists each grade of plating before the one it is raised to.
        foreach (var id in comp.Refits)
        {
            var index = picks.FindIndex(pick => LineOf(pick.Refit) == id.Id);
            if (index < 0 || !_prototype.TryIndex(id, out var refit))
                continue;

            sold++;
            var (order, tier) = picks[index];
            if (tier > refit.Tiers.Count)
                return Loc.GetString("drydock-console-refit-tier-unavailable");

            List<WGDrydockWorkItem> work;
            if (refit.Effect is WGHullPlatingRefit plating)
                work = BuildPlatingSteps(ship, comp, refit, plating, order, tier, walls);
            else if (BuildWork(ship, comp, order, out work, tier) != null)
                continue;

            foreach (var step in work)
            {
                if (!byTarget.TryGetValue(step.Target, out var item))
                {
                    item = new WGDrydockWorkItem
                    {
                        Kind = WGDrydockWorkKind.Upgrade,
                        Target = step.Target,
                        LocalPos = step.LocalPos,
                        Recorded = false,
                        RefitMaterials = new Dictionary<string, int>(),
                        RefitUnits = new List<WGDrydockRefitUnits>(),
                        Steps = new List<WGDrydockWorkItem>(),
                    };
                    byTarget[step.Target] = item;
                    items.Add(item);
                }

                item.Steps!.Add(step);
                item.Cost += step.Cost;
                item.RefitCost += step.RefitCost;
                AddBill(item.RefitMaterials!, step.RefitMaterials ?? new Dictionary<string, int>());
                item.RefitUnits!.AddRange(step.RefitUnits ?? new List<WGDrydockRefitUnits>());
            }
        }

        // A line named twice, or one this console doesn't sell.
        if (sold != picks.Count)
            return Loc.GetString("drydock-console-unknown-refit");

        return items.Count == 0 ? Loc.GetString("wg-drydock-fit-all-nothing") : null;
    }

    /// <summary>
    /// The walls a plating line takes once the lines before it are done: those it takes now and those raised to its grade.
    /// <paramref name="walls"/> holds what each wall will be by then, and is brought up to date.
    /// </summary>
    private List<WGDrydockWorkItem> BuildPlatingSteps(EntityUid ship, WGDrydockConsoleComponent comp, WGShipRefitPrototype refit,
        WGHullPlatingRefit plating, string order, int tier, Dictionary<EntityUid, string> walls)
    {
        var work = new List<WGDrydockWorkItem>();
        if (refit.Tiers.Count == 0 || !TryComp<MapGridComponent>(ship, out var grid))
            return work;

        var survey = _refits.Survey(ship, refit, Math.Max(1, tier));
        var targets = new List<WGRefitTarget>(survey.Below);
        foreach (var (wall, grade) in walls)
        {
            if (!plating.Plating.ContainsKey(grade))
                continue;

            var raised = new WGRefitTarget(wall, Transform(wall).LocalPosition, survey.Tier);
            raised.Lacking[0] = 1;
            targets.Add(raised);
        }

        // Priced as BuildRefitWork prices the whole line, then cut to the picked side.
        var owned = _refits.GetRefit(ship, refit.ID).Tier;
        var left = _refits.CoverageLeft(ship, refit, survey);
        var sided = WGRefitSideOrder.TryParse(order, out _, out var side);
        var front = sided ? HelmTurn(ship) : Angle.Zero;
        foreach (var target in targets)
        {
            var step = RefitItem(refit, owned, target, ref left, comp);
            if (sided && WGRefitSideOrder.SideOf(target.LocalPos, grid.LocalAABB, front) != side)
                continue;

            var now = walls.GetValueOrDefault(target.Entity) ?? MetaData(target.Entity).EntityPrototype?.ID;
            if (now == null || !plating.Plating.TryGetValue(now, out var next))
                continue;

            walls[target.Entity] = next.Id;
            work.Add(step);
        }

        return work;
    }

    /// <summary>Whether a fit-everything order would now cost more than the price it was confirmed at.</summary>
    private static bool PricedAbove(string? upgrade, int price)
    {
        return WGRefitBundle.TryParse(upgrade, out var quoted, out _) && price > quoted;
    }

    /// <summary>Whether a fit-everything order would now take more of any material or part than the bill it was confirmed at.</summary>
    private static bool BilledAbove(string? upgrade, List<WGDrydockWorkItem> items)
    {
        return WGRefitBundle.IsBundle(upgrade)
               && WGRefitBundle.Exceeds(WGRefitBundle.Bill(SumBills(items), SumParts(items)), WGRefitBundle.ReadBill(upgrade));
    }

    /// <summary>The refit line an order is for: the line of a side order, else the refit itself.</summary>
    private static string LineOf(string order)
    {
        return WGRefitSideOrder.TryParse(order, out var line, out _) ? line : order;
    }

    /// <summary>What each line in a fit-everything job costs, each rounded as its own job would be.</summary>
    private Dictionary<string, int> LinePrices(EntityUid console, List<WGDrydockWorkItem> items)
    {
        var costs = new Dictionary<string, int>();
        foreach (var item in items)
        {
            foreach (var step in item.Steps ?? new List<WGDrydockWorkItem>())
            {
                if (step.Upgrade is { } line)
                    costs[line] = costs.GetValueOrDefault(line) + step.Cost;
            }
        }

        return costs.ToDictionary(cost => cost.Key, cost => YardPrice(console, cost.Value));
    }

    /// <summary>
    /// Most seconds a fit-everything job on this many units takes. The cranes' power only comes up to their working draw
    /// once they start, so the work that costs is on top.
    /// </summary>
    private int FitAllSeconds(WGDrydockConsoleComponent comp, EntityUid ship, List<EntityUid> cranes, int units)
    {
        var ready = ReadyCranes(cranes);
        var power = ready.Select(CranePower).DefaultIfEmpty(1f).Min();
        var draw = ready.Where(crane => HasComp<PowerConsumerComponent>(crane)).Sum(crane => Comp<WGDrydockCraneComponent>(crane).WorkingLoad);
        var ramp = draw / Math.Max(1f, comp.PowerRampRate) * RampLoss;
        var time = FitAllTime(comp, ready, units, DeployTime(ship, ready));
        return (int) MathF.Ceiling(time / Math.Max(WGDrydockCraneComponent.StallRatio, power) + ramp);
    }

    /// <summary>
    /// Seconds a fit-everything job gets at full power, within the console's limit. A unit is one crane's work from start to
    /// end, so the last ones take a whole turn however few they are. Cranes that fall behind this hurry.
    /// </summary>
    private float FitAllTime(WGDrydockConsoleComponent comp, List<EntityUid> cranes, int units, float deploy)
    {
        var slowest = cranes.Select(crane => Math.Max(0.01f, Comp<WGDrydockCraneComponent>(crane).SpeedMultiplier)).DefaultIfEmpty(1f).Min();
        var turns = MathF.Ceiling(units / (float) Math.Max(1, cranes.Count));
        return Math.Min(comp.MaxFitAllDuration, deploy + turns * (comp.UpgradeWorkTime / slowest + QuotedTrip) + QuotedSlack);
    }

    /// <summary>The part of a fit-everything job's time its cranes are paced to, which leaves the slack for the last trips.</summary>
    private static float FitAllPaced(float time)
    {
        return Math.Min(time - QuotedSlack, time * FitAllPace);
    }

    /// <summary>Seconds a job's cranes need to deploy over a ship, or to the far end of the berth for one that isn't in yet.</summary>
    private float DeployTime(EntityUid ship, List<EntityUid> cranes)
    {
        if (cranes.Count == 0 || !TryComp<MapGridComponent>(ship, out var grid))
            return 0f;

        var corners = HullCorners(ship, grid);
        var berthed = cranes.Any(crane => CompOrNull<WGDrydockCraneComponent>(crane)?.LinkedConsole is { } console
            && TryComp<WGDrydockConsoleComponent>(console, out var consoleComp) && HasTilesInBerth(console, consoleComp, ship));
        var longest = 0f;
        for (var i = 0; i < cranes.Count; i++)
        {
            var crane = Comp<WGDrydockCraneComponent>(cranes[i]);
            var target = berthed
                ? DeployTarget(cranes[i], crane, i, cranes.Count, corners)
                : new CraneTarget(crane.MaxArm, crane.MaxArm, crane.MaxExtension, crane.MaxExtension, 0f);
            longest = Math.Max(longest, MoveTime(crane, target));
        }

        return longest + DeploySettle;
    }

    /// <summary>
    /// When a trip and the least work at its end take longer than each unit left has, has the crane do the nearest units
    /// it reaches at the same stop, so the job keeps its time limit however large the hull is.
    /// </summary>
    private void TakeAlong(WGDrydockConsoleComponent comp, WGDrydockJobComponent job, WGDrydockJobSlot slot, WGDrydockWorkItem item,
        float travel, TimeSpan curTime)
    {
        var share = 1f + (float) job.Pending.Count / job.Slots.Count;
        var each = (float) (job.Deadline - curTime).TotalSeconds / share;
        var stop = travel + MinWorkTime;
        if (each >= stop || job.Pending.Count == 0)
            return;

        var extra = each * MaxAlso <= stop ? MaxAlso : (int) MathF.Ceiling(stop / each) - 1;
        var own = ReachOf(job.Ship, slot.Crane);
        _along.Clear();
        for (var i = 0; i < job.Pending.Count; i++)
        {
            var candidate = job.Pending[i];
            if (!TileBusy(job, slot, candidate) && Reaches(comp, own, candidate.LocalPos))
                _along.Add((i, (candidate.LocalPos - item.LocalPos).LengthSquared()));
        }

        // The highest index goes first, so the others still point at their items.
        foreach (var (index, _) in _along.OrderBy(near => near.Distance).Take(extra).OrderByDescending(near => near.Index).ToList())
        {
            slot.Also.Add(job.Pending[index]);
            job.Pending.RemoveAt(index);
        }
    }

    /// <summary>Puts every refit of a fit-everything item on its target, following it when one replaces the entity.</summary>
    private void ApplySteps(EntityUid target, List<WGDrydockWorkItem> steps)
    {
        foreach (var step in steps)
        {
            if (TerminatingOrDeleted(target))
                return;

            if (step.Upgrade is { } line && _prototype.TryIndex<WGShipRefitPrototype>(line, out var refit))
                target = _refits.Apply(refit, target, step.Tier);
        }
    }
}
