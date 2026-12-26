using System.Linq;
using Content.Shared._WG.Inspector;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Inspector.Cards;

/// <summary>The liquids in an entity, through the solution system, so that reactions and looks follow.</summary>
public sealed partial class WGInspectorSolutionCard : WGInspectorCard
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override string Component => "SolutionContainerManager";
    public override string Title => "wg-inspector-card-solution";

    public override void Fill(EntityUid uid, List<WGInspectorCardLine> lines)
    {
        foreach (var (name, entity) in Solutions(uid))
        {
            var solution = entity.Comp.Solution;
            var fill = Button("fill", name, "wg-inspector-card-solution-fill", "fill-drip");
            fill.Input = WGInspectorInput.PrototypeAndNumber;
            fill.ProtoKind = "reagent";
            fill.Number = Number(solution.AvailableVolume.Float());

            var line = new WGInspectorCardLine
            {
                Text = Loc.GetString("wg-inspector-card-solution-name",
                    ("name", name),
                    ("volume", Number(solution.Volume.Float())),
                    ("max", Number(solution.MaxVolume.Float()))),
                Link = Entities.GetNetEntity(entity.Owner),
                Buttons = { fill },
            };
            if (solution.Volume > FixedPoint2.Zero)
                line.Buttons.Add(Button("empty", name, "wg-inspector-card-solution-empty", "eraser"));

            lines.Add(line);
            foreach (var reagent in solution.Contents)
            {
                var id = reagent.Reagent.Prototype;
                lines.Add(new WGInspectorCardLine
                {
                    Text = Loc.GetString("wg-inspector-card-solution-reagent",
                        ("name", _prototypes.TryIndex<ReagentPrototype>(id, out var prototype) ? prototype.LocalizedName : id),
                        ("amount", Number(reagent.Quantity.Float()))),
                    Depth = 1,
                    Buttons = { Button("remove", $"{name}\n{id}", "wg-inspector-card-solution-remove", "xmark") },
                });
            }
        }
    }

    public override WGInspectorCardOutcome Act(EntityUid uid, WGInspectorCardRequest request)
    {
        var target = request.Target.Split('\n');
        var name = target[0];
        if (!TryFind(uid, name, out var entity))
            return Refuse("wg-inspector-refuse-changed");

        var solutions = Sys<SharedSolutionContainerSystem>();
        var before = entity.Comp.Solution.Clone();
        switch (request.Action)
        {
            case "fill":
                if (!_prototypes.HasIndex<ReagentPrototype>(request.Prototype))
                    return Refuse("wg-inspector-refuse-prototype", ("kind", "reagent"), ("id", request.Prototype));

                var room = entity.Comp.Solution.AvailableVolume.Float();
                if (!TryNumber(request.Number, out var amount) || amount <= 0 || amount > room)
                    return Refuse("wg-inspector-refuse-between", ("min", "0"), ("max", Number(room)));

                solutions.TryAddReagent(entity, request.Prototype, FixedPoint2.New(amount), out var accepted);
                if (accepted <= FixedPoint2.Zero)
                    return Refuse("wg-inspector-refuse-kept");

                break;
            case "empty":
                solutions.RemoveAllSolution(entity);
                break;
            default:
                var reagent = entity.Comp.Solution.Contents.FirstOrDefault(entry => entry.Reagent.Prototype == target[^1]);
                if (reagent.Quantity <= FixedPoint2.Zero || !solutions.RemoveReagent(entity, reagent))
                    return Refuse("wg-inspector-refuse-changed");

                break;
        }

        var after = TryFind(uid, name, out var changed) ? Describe(changed.Comp.Solution) : string.Empty;
        return new WGInspectorCardOutcome(
            true,
            Loc.GetString("wg-inspector-card-solution-done", ("name", name)),
            Describe(before),
            after,
            () => Restore(uid, name, before));
    }

    private bool Restore(EntityUid uid, string name, Solution before)
    {
        if (!TryFind(uid, name, out var entity))
            return false;

        var solutions = Sys<SharedSolutionContainerSystem>();
        solutions.RemoveAllSolution(entity);
        solutions.ForceAddSolution(entity, before.Clone());
        return true;
    }

    private bool TryFind(EntityUid uid, string name, out Entity<SolutionComponent> solution)
    {
        foreach (var (other, entity) in Solutions(uid))
        {
            if (other != name)
                continue;

            solution = entity;
            return true;
        }

        solution = default;
        return false;
    }

    private List<(string Name, Entity<SolutionComponent> Entity)> Solutions(EntityUid uid)
    {
        var list = new List<(string Name, Entity<SolutionComponent> Entity)>();
        if (!Entities.TryGetComponent<SolutionContainerManagerComponent>(uid, out var manager))
            return list;

        foreach (var (name, entity) in Sys<SharedSolutionContainerSystem>().EnumerateSolutions((uid, manager), false))
        {
            if (name != null)
                list.Add((name, entity));
        }

        return list;
    }

    private static string Describe(Solution solution)
    {
        return string.Join(", ", solution.Contents.Select(entry => $"{entry.Reagent.Prototype} {entry.Quantity}"));
    }
}
