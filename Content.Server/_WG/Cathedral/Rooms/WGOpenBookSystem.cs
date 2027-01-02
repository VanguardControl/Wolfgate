using System.Linq;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.Database;
using Content.Shared.Paper;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Rooms;

/// <summary>The book that lies open on the desk by the Scriptorium's window.</summary>
[RegisterComponent, Access(typeof(WGOpenBookSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGOpenBookComponent : Component
{
    /// <summary>What stands in it now, first to last.</summary>
    [ViewVariables]
    public readonly List<string> Lines = new();

    /// <summary>Where it lies. Nobody writes in it anywhere else.</summary>
    [ViewVariables]
    public MapCoordinates? Desk;
}

/// <summary>What a visitor writes on the Shard's ground appears in the open book a breath later, under the name kept for them.</summary>
public sealed partial class WGOpenBookSystem : EntitySystem
{
    /// <summary>Most entries in it, and the longest.</summary>
    public const int Entries = 12, Letters = 300;

    /// <summary>Tiles from its desk at which it still lies there.</summary>
    private const float OnDesk = 1.5f;

    private static readonly TimeSpan After = TimeSpan.FromSeconds(WGCathedralBreath.Length);

    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    private readonly Queue<(TimeSpan When, string Name, string Text, string By)> _due = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        // As they meant it, before the song has got at it: here it is copied out fair.
        SubscribeLocalEvent<WGWrittenTextEvent>(OnWritten, before: new[] { typeof(WGCodaTabooSystem) });
        SubscribeLocalEvent<WGOpenBookComponent, MapInitEvent>(OnInit);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
    }

    private void OnInit(Entity<WGOpenBookComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Desk = _transform.GetMapCoordinates(ent);
    }

    /// <summary>It has only this evening in it.</summary>
    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Up && args.From != WGCathedralPhase.Sinking)
            Clear();
    }

    private void OnWritten(ref WGWrittenTextEvent args)
    {
        if (args.On is not { } sheet || HasComp<WGOpenBookComponent>(sheet) || !TryComp<PaperComponent>(sheet, out var paper) || paper.StampedBy.Count > 0
            || !TryComp<WGCathedralVisitorComponent>(args.Writer, out var visitor) || visitor.Quiet || !_chapels.Kept(WGCathedralChapelKind.OrganLoft))
            return;

        // Nothing that is written aboard a ship. In the crypts nobody is a visitor.
        var xform = Transform(args.Writer);
        if (xform.GridUid != xform.MapUid || !_world.OnWorld(xform.MapUid))
            return;

        // Only what is new on it.
        var text = args.Text.StartsWith(paper.Content, StringComparison.Ordinal) ? args.Text[paper.Content.Length..] : args.Text;
        text = FormattedMessage.RemoveMarkupPermissive(text).Trim();
        if (text.Length == 0)
            return;

        if (text.Length > Letters)
            text = text[..Letters];
        _due.Enqueue((_timing.CurTime + After, visitor.Kept.Length == 0 ? Loc.GetString("wg-cathedral-open-book-nobody") : visitor.Kept, text,
            ToPrettyString(args.Writer).ToString() ?? string.Empty));
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        while (_due.TryPeek(out var next) && _timing.CurTime >= next.When)
        {
            _due.Dequeue();
            Write(next.Name, next.Text, next.By);
        }
    }

    private void Write(string name, string text, string by)
    {
        var entry = Loc.GetString("wg-cathedral-open-book-entry", ("name", FormattedMessage.EscapeText(name)), ("text", FormattedMessage.EscapeText(text)));
        var books = EntityQueryEnumerator<WGOpenBookComponent, PaperComponent>();
        while (books.MoveNext(out var uid, out var book, out var paper))
        {
            var at = _transform.GetMapCoordinates(uid);
            if (book.Desk is not { } desk || desk.MapId != at.MapId || (desk.Position - at.Position).Length() > OnDesk)
                continue;

            book.Lines.Add(entry);
            if (book.Lines.Count > Entries)
                book.Lines.RemoveRange(0, book.Lines.Count - Entries);

            _paper.SetContent((uid, paper), string.Join("\n\n", book.Lines));
            _log.Add(LogType.Chat, LogImpact.Low, $"{ToPrettyString(uid):entity} has in it what {by} wrote a breath before: {text}");
        }
    }

    /// <summary>Wipes what is in it, and what is still to come. Says how many entries there were.</summary>
    public int Clear()
    {
        var count = _due.Count;
        _due.Clear();
        var books = AllEntityQuery<WGOpenBookComponent, PaperComponent>();
        while (books.MoveNext(out var uid, out var book, out var paper))
        {
            count += book.Lines.Count;
            book.Lines.Clear();
            _paper.SetContent((uid, paper), string.Empty);
        }

        return count;
    }

    /// <summary>What stands in the book now.</summary>
    public IEnumerable<string> Read() => EntityQuery<WGOpenBookComponent>().SelectMany(book => book.Lines);
}
