using System.Linq;
using System.Numerics;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared.Dataset;
using Content.Shared.Examine;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Land;

/// <summary>A headstone in a yard. Whose it is comes from where it stands.</summary>
[RegisterComponent, Access(typeof(WGHeadstoneSystem))]
public sealed partial class WGHeadstoneComponent : Component;

/// <summary>What a headstone says.</summary>
public enum WGHeadstoneState : byte
{
    /// <summary>The name of somebody who was lost before.</summary>
    Old,

    /// <summary>The name of somebody who died this round.</summary>
    Fresh,

    /// <summary>Nothing yet.</summary>
    Blank,

    /// <summary>A name that has been taken off it: they came home.</summary>
    Gone,
}

/// <summary>
/// The names in the yards. The stones by each chapel that are nearest its road wait for this round's dead, who go to the
/// road toward which they fell. The rest have the Wall's latest names, and made-up ones after those.
/// </summary>
public sealed partial class WGHeadstoneSystem : EntitySystem
{
    /// <summary>Stones that wait by each chapel.</summary>
    public const int Waiting = 8;

    private static readonly ProtoId<DatasetPrototype> FirstNames = "names_first", LastNames = "names_last";

    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralSystem _cathedral = default!;

    /// <summary>The number of every stone that has been there for a long time.</summary>
    private readonly Dictionary<Vector2i, int> _old = new();

    /// <summary>The chapel of every stone that waits, and how many are taken before it.</summary>
    private readonly Dictionary<Vector2i, (int Chapel, int Place)> _waiting = new();

    /// <summary>The Wall's names as they were when the first of these stones was read.</summary>
    private readonly List<string> _names = new();
    private WGCathedralPlan? _plan;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHeadstoneComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>A name off the pilgrims' own list, always the same one for the same number.</summary>
    public string MadeUp(int number)
    {
        var first = _proto.Index(FirstNames).Values;
        var last = _proto.Index(LastNames).Values;
        return $"{first[WGCathedralSight.Pick(number, first.Count)]} {last[WGCathedralSight.Pick(number + 15485863, last.Count)]}";
    }

    /// <summary>What the stone on a tile of the plan says.</summary>
    public (string Name, WGHeadstoneState State) Read(WGCathedralPlan plan, Vector2i tile)
    {
        Sort(plan);
        if (_waiting.TryGetValue(tile, out var place))
            return Fallen(plan)[place.Chapel].ElementAtOrDefault(place.Place) is { } fresh ? (fresh, WGHeadstoneState.Fresh) : (string.Empty, WGHeadstoneState.Blank);

        var number = _old.GetValueOrDefault(tile);
        if (number >= _names.Count)
            return (MadeUp(number), WGHeadstoneState.Old);

        return _cathedral.HasLost(_names[number]) ? (_names[number], WGHeadstoneState.Old) : (string.Empty, WGHeadstoneState.Gone);
    }

    /// <summary>The stones by a chapel that wait for this round's dead, the first to be taken first.</summary>
    public IEnumerable<Vector2i> WaitingAt(WGCathedralPlan plan, int chapel)
    {
        Sort(plan);
        return _waiting.Where(pair => pair.Value.Chapel == chapel).OrderBy(pair => pair.Value.Place).Select(pair => pair.Key);
    }

    /// <summary>This round's dead by chapel. Whoever finds no room by their own road lies by the next.</summary>
    private List<string>[] Fallen(WGCathedralPlan plan)
    {
        var count = plan.Chapels.Length;
        var fallen = Enumerable.Range(0, count).Select(_ => new List<string>()).ToArray();
        foreach (var (name, at) in _cathedral.FallenThisRound())
        {
            var own = Toward(plan, name, at);
            for (var n = 0; n < count; n++)
            {
                if (fallen[(own + n) % count] is not { Count: < Waiting } yard)
                    continue;

                yard.Add(name);
                break;
            }
        }

        return fallen;
    }

    /// <summary>The chapel on the road that runs toward where somebody fell; any one, always the same, if nobody knows where that was.</summary>
    private static int Toward(WGCathedralPlan plan, string name, Vector2? at)
    {
        if (at is not { } there || there.LengthSquared() < 1f)
            return Math.Abs(name.Aggregate(17, (hash, letter) => unchecked(hash * 31 + letter)) % plan.Chapels.Length);

        return Enumerable.Range(0, plan.Chapels.Length).MaxBy(k => Vector2.Dot(Vector2.Normalize(plan.Chapels[k].Centre), there));
    }

    /// <summary>Gives every stone of a plan its place, once.</summary>
    private void Sort(WGCathedralPlan plan)
    {
        if (_plan == plan)
            return;

        _plan = plan;
        _old.Clear();
        _waiting.Clear();
        _names.Clear();
        _names.AddRange(_cathedral.Wall.Except(_cathedral.DeadThisRound()));
        var stones = plan.Cells.Where(pair => pair.Value == WGCathedralCell.YardGrave).Select(pair => pair.Key)
            .OrderBy(tile => WGCathedralSight.Share(tile.X + 53, tile.Y)).ThenBy(tile => tile.X).ToList();
        for (var k = 0; k < plan.Chapels.Length; k++)
        {
            var centre = plan.Chapels[k].Centre;
            var road = plan.Roads[plan.Chapels[k].Road].Line;
            var nearest = stones.Where(tile => (tile - centre).Length <= WGCathedralPlanner.ChapelYard)
                .OrderBy(tile => road.Min(point => (point - tile).LengthSquared())).Take(Waiting).ToList();
            for (var place = 0; place < nearest.Count; place++)
            {
                _waiting[nearest[place]] = (k, place);
            }
        }

        foreach (var tile in stones.Where(tile => !_waiting.ContainsKey(tile)))
        {
            _old[tile] = _old.Count;
        }
    }

    private void OnExamined(Entity<WGHeadstoneComponent> ent, ref ExaminedEvent args)
    {
        var xform = Transform(ent);
        if (!TryComp<WGCathedralLandComponent>(xform.MapUid, out var land) || land.Plan is not { } plan)
            return;

        var (name, state) = Read(plan, _transform.GetWorldPosition(xform).Floored() - land.Origin);
        args.PushText(state switch
        {
            WGHeadstoneState.Blank => Loc.GetString("wg-cathedral-stone-blank"),
            WGHeadstoneState.Gone => Loc.GetString("wg-cathedral-stone-gone"),
            _ when name == Name(args.Examiner) => Loc.GetString("wg-cathedral-stone-yours"),
            WGHeadstoneState.Fresh => Loc.GetString("wg-cathedral-stone-fresh", ("name", name)),
            _ => Loc.GetString("wg-cathedral-stone-old", ("name", name)),
        });
    }
}
