#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.PlanetCities;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.PlanetCities;

/// <summary>Every kind of hub can be walked through, and nothing in it stands where it shouldn't, whatever the numbers.</summary>
[TestFixture]
public sealed class HubPlannerTest
{
    private const int Seasons = 30;

    private static readonly Vector2i[] Steps = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    [TestCase(72)]
    [TestCase(108)]
    public async Task EveryFormCanBeBuiltAndWalked(int half)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        List<WGHubFormPrototype> forms = new();
        await server.WaitAssertion(() =>
        {
            forms = server.ProtoMan.EnumeratePrototypes<WGHubFormPrototype>().ToList();
            Assert.That(forms, Is.Not.Empty);
            foreach (var form in forms)
            {
                Assert.That(server.ResolveDependency<ILocalizationManager>().HasString(form.Name), $"{form.ID} has no name.");
                Assert.That(form.Lots.Count > 0 != form.Things.Count > 0, $"{form.ID} has to have either lots or things.");
                Assert.That(form.Lots.Count == 0 || form.Uses.Count > 0, $"{form.ID} doesn't say what its lots are for.");
            }
        });
        await pair.CleanReturnAsync();

        var faults = new List<string>();
        Parallel.For(1, Seasons + 1, new ParallelOptions { MaxDegreeOfParallelism = 4 }, season =>
        {
            var centre = WGHubPlanner.PlanCentre(season, half);
            var found = CentreFaults(centre).ToList();
            foreach (var form in forms)
            foreach (var folk in Enum.GetValues<WGHubFolk>())
            {
                found.AddRange(PlanFaults(WGHubPlanner.Plan(centre, form, folk, season * 17 + (int) folk), form, folk).Select(fault => $"{form.ID} {folk}: {fault}"));
            }

            lock (faults)
            {
                faults.AddRange(found.Select(fault => $"season {season}, {fault}"));
            }
        });
        Assert.That(faults, Is.Empty);
    }

    /// <summary>The middle stays for a season, and the rest changes with the other number.</summary>
    [Test]
    public void ARestartChangesAllButTheMiddle()
    {
        var form = new WGHubFormPrototype
        {
            Block = 26,
            Lots = new List<Vector2i> { new(16, 16), new(12, 12), new(8, 8) },
            Uses = new Dictionary<WGHubLotUse, float> { [WGHubLotUse.Home] = 1, [WGHubLotUse.Park] = 1 },
        };
        var centre = WGHubPlanner.PlanCentre(7, 108);
        var again = WGHubPlanner.PlanCentre(7, 108);
        var today = WGHubPlanner.Plan(centre, form, WGHubFolk.Residents, 1);
        var sameDay = WGHubPlanner.Plan(again, form, WGHubFolk.Residents, 1);
        var tomorrow = WGHubPlanner.Plan(centre, form, WGHubFolk.Residents, 2);
        Assert.Multiple(() =>
        {
            Assert.That(again.Plots, Is.EqualTo(centre.Plots));
            Assert.That(again.Ways, Is.EqualTo(centre.Ways));
            Assert.That(sameDay.Lots, Is.EqualTo(today.Lots));
            Assert.That(tomorrow.Lots, Is.Not.EqualTo(today.Lots));
            Assert.That(WGHubPlanner.PlanCentre(8, 108).Plots, Is.Not.EqualTo(centre.Plots));
        });
    }

    private static IEnumerable<string> CentreFaults(WGHubCentre centre)
    {
        var settings = centre.Settings;
        if (centre.Plots.Count != settings.Plots)
            yield return $"{centre.Plots.Count} shop plots";
        if (centre.Ways.Count != settings.Ways)
            yield return $"{centre.Ways.Count} ways out";

        for (var x = -settings.Respect; x < settings.Respect; x++)
        for (var y = -settings.Respect; y < settings.Respect; y++)
        {
            if (x * x + y * y >= settings.Respect * settings.Respect || centre[x, y] <= 0)
                continue;

            yield return "the clearing is smaller than the space that has to stay free";
            yield break;
        }
    }

    private static IEnumerable<string> PlanFaults(WGHubPlan plan, WGHubFormPrototype form, WGHubFolk folk)
    {
        var all = plan.Lots.Select(lot => lot.Area).Concat(plan.Things.Select(thing => thing.Area)).Concat(plan.Centre.Plots).ToList();
        var least = form.Things.Count > 0 ? (int) (form.ThingCount * plan.Half * plan.Half / (108f * 108f) / 2) : 5;
        if (all.Count < plan.Centre.Plots.Count + least)
            yield return $"only {all.Count - plan.Centre.Plots.Count} places beside the shop plots";

        var ground = plan.Half - WGHubPlanner.Rim;
        for (var i = 0; i < all.Count; i++)
        {
            var area = all[i];
            if (area.Left < -ground || area.Bottom < -ground || area.Right > ground || area.Top > ground)
                yield return $"{area} is outside";
            if (Tiles(area).Any(tile => plan.Centre[tile.X, tile.Y] <= 0))
                yield return $"{area} is in the clearing";
            if (all.Skip(i + 1).Any(other => WGHubPlanner.Overlaps(area, other)))
                yield return $"{area} overlaps something";
        }

        if ((folk == WGHubFolk.PlayersOnly || form.Deserted)
            && (plan.Lots.Any(lot => lot.Use is WGHubLotUse.Shop or WGHubLotUse.Home) || plan.Things.Any(thing => thing.Shop)))
            yield return "somebody lives there on a day with only players";

        var reached = new HashSet<Vector2i> { Vector2i.Zero };
        var open = new Stack<Vector2i>();
        open.Push(Vector2i.Zero);
        while (open.TryPop(out var tile))
        {
            foreach (var step in Steps)
            {
                var next = tile + step;
                if (plan.Contains(next.X, next.Y) && plan[next.X, next.Y] is not (WGHubTile.Taken or WGHubTile.Water) && reached.Add(next))
                    open.Push(next);
            }
        }

        foreach (var plot in plan.Centre.Plots)
        {
            if (!Tiles(plot).Any(tile => Steps.Any(step => reached.Contains(tile + step))))
                yield return $"the shop plot {plot} is out of reach";
        }

        if (!reached.Any(tile => tile.X == -plan.Half) || !reached.Any(tile => tile.X == plan.Half - 1)
            || !reached.Any(tile => tile.Y == -plan.Half) || !reached.Any(tile => tile.Y == plan.Half - 1))
            yield return "an edge is out of reach";
    }

    private static IEnumerable<Vector2i> Tiles(Box2i area)
    {
        for (var y = area.Bottom; y < area.Top; y++)
        for (var x = area.Left; x < area.Right; x++)
        {
            yield return new Vector2i(x, y);
        }
    }
}
