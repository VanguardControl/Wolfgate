using System.Linq;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Strange;
using Content.Shared.Dataset;
using Content.Shared.Humanoid;
using Content.Shared.Paper;
using Content.Shared.UserInterface;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Rooms;

/// <summary>What is written on a page of the Shard's.</summary>
public enum WGCathedralPageKind : byte
{
    /// <summary>Those who have come in, ticked off, and whoever is reading it.</summary>
    Names,

    /// <summary>A ship's log, that somebody has gone on writing.</summary>
    Log,

    /// <summary>One page, read so often that the book lies open at it.</summary>
    Open,

    /// <summary>Thirty names on the one watch, a few of them people who are about this round.</summary>
    Watch,
}

/// <summary>Paper that nobody has written on until somebody comes to read it.</summary>
[RegisterComponent, Access(typeof(WGCathedralPageSystem))]
public sealed partial class WGCathedralPageComponent : Component
{
    [DataField(required: true)]
    public WGCathedralPageKind Kind;

    [ViewVariables]
    public bool Written;
}

/// <summary>Writes the Shard's papers and books as they are first opened, and lays out the few that are found once in a round.</summary>
public sealed partial class WGCathedralPageSystem : EntitySystem
{
    /// <summary>Lines there are of each kind in <c>papers.ftl</c>, and lines of a log to a book.</summary>
    private const int Logs = 14, Pages = 6, LogLines = 5;

    /// <summary>Names on the watch bill, and the most of them that are somebody's who is about.</summary>
    private const int OnWatch = 30, Known = 6;

    private static readonly ProtoId<DatasetPrototype> FirstNames = "names_first", LastNames = "names_last";

    /// <summary>Each lies somewhere on the Shard in place of a list of names.</summary>
    private static readonly EntProtoId[] Found =
    {
        "WGCathedralPaperLetter", "WGCathedralPaperMason", "WGCathedralPaperFare", "WGCathedralPaperWasher",
        "WGCathedralPaperStone", "WGCathedralPaperLamp", "WGCathedralPaperFlight", "WGCathedralPaperHome",
    };

    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGOneRoomSystem _room = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralPageComponent, BeforeActivatableUIOpenEvent>(OnOpened);
        SubscribeLocalEvent((ref WGCathedralBuiltEvent args) => _chores.Add(args.Ground, OnBuilt));
    }

    private void OnBuilt(Entity<WGCathedralLandComponent> ground)
    {
        var land = ground.Comp;
        var sheets = new List<EntityUid>();
        var pages = EntityQueryEnumerator<WGCathedralPageComponent, TransformComponent>();
        while (pages.MoveNext(out var uid, out var page, out var xform))
        {
            // None of them in a house that nobody can go into.
            if (page.Kind == WGCathedralPageKind.Names && (xform.MapUid == ground || xform.MapUid == land.Below)
                && !(xform.MapUid == ground && _room.IsBehind(ground, _transform.GetWorldPosition(xform))))
                sheets.Add(uid);
        }

        _random.Shuffle(sheets);
        foreach (var (sheet, paper) in sheets.Zip(Found))
        {
            SpawnAttachedTo(paper, Transform(sheet).Coordinates);
            QueueDel(sheet);
        }
    }

    private void OnOpened(Entity<WGCathedralPageComponent> ent, ref BeforeActivatableUIOpenEvent args)
    {
        if (ent.Comp.Written || !TryComp<PaperComponent>(ent, out var paper))
            return;

        ent.Comp.Written = true;
        // Somebody may have written on it before anyone read it.
        if (paper.Content.Length == 0)
            _paper.SetContent((ent, paper), Text(ent.Comp.Kind, args.User));
    }

    /// <summary>What stands on a page of some kind, for whoever opens it first.</summary>
    private string Text(WGCathedralPageKind kind, EntityUid reader)
    {
        switch (kind)
        {
            case WGCathedralPageKind.Names:
                var first = _proto.Index(FirstNames).Values;
                var last = _proto.Index(LastNames).Values;
                var names = Enumerable.Range(0, _random.Next(7, 12))
                    .Select(_ => Loc.GetString("wg-cathedral-page-name-in", ("name", $"{_random.Pick(first)} {_random.Pick(last)}")))
                    .Append(Loc.GetString("wg-cathedral-page-name", ("name", FormattedMessage.EscapeText(Name(reader)))));
                return string.Join('\n', names.Prepend(Loc.GetString("wg-cathedral-page-names")));
            case WGCathedralPageKind.Watch:
                var about = new List<string>();
                var players = EntityQueryEnumerator<ActorComponent, HumanoidAppearanceComponent>();
                while (players.MoveNext(out var uid, out _, out _))
                {
                    if (uid != reader)
                        about.Add(FormattedMessage.EscapeText(Name(uid)));
                }

                _random.Shuffle(about);
                var watch = about.Take(Known).ToList();
                var firsts = _proto.Index(FirstNames).Values;
                var lasts = _proto.Index(LastNames).Values;
                while (watch.Count < OnWatch)
                {
                    watch.Add($"{_random.Pick(firsts)} {_random.Pick(lasts)}");
                }

                _random.Shuffle(watch);
                return string.Join('\n', watch.Prepend(Loc.GetString("wg-cathedral-page-watch")));
            case WGCathedralPageKind.Log:
                var lines = Enumerable.Range(1, Logs).ToArray();
                _random.Shuffle(lines);
                return string.Join("\n\n", lines.Take(LogLines).Order().Select(line => Loc.GetString($"wg-cathedral-page-log-{line}")));
            default:
                return Loc.GetString($"wg-cathedral-page-open-{_random.Next(1, Pages + 1)}");
        }
    }
}
