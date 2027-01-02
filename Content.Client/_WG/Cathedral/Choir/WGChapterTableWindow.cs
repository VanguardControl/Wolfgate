using System.Linq;
using System.Numerics;
using Content.Client._WG.Remade;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Cathedral.Choir;
using Content.Shared._WG.Cathedral.Feasts;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using static Content.Client._WG.Cathedral.Choir.WGChoirWindows;

namespace Content.Client._WG.Cathedral.Choir;

/// <summary>The chart on the Chapter House's table: which world the next rising is to be near, and which feast it keeps.</summary>
public sealed partial class WGChapterTableWindow : FancyWindow
{
    /// <summary>Puts a plan forward, or agrees to the one that lies there.</summary>
    public event Action<WGChapterPlan>? Planned;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private readonly WGChapterChartControl _chart;
    private readonly OptionButton _feast;
    private readonly RichTextLabel _rule = new();
    private readonly Label _settled = Line(string.Empty);
    private readonly Label _proposed = Line(string.Empty, WGMonolithTheme.Ash);
    private readonly BoxContainer _choosing;
    private readonly Button _agree;
    private readonly List<string?> _feasts = new();
    private WGChapterTableState? _state;
    private string? _chosen;

    public WGChapterTableWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("wg-cathedral-chapter-title");
        SetSize = new Vector2(440, 640);
        var body = new PanelContainer { VerticalExpand = true, PanelOverride = WGMonolithTheme.Panel(WGMonolithTheme.Stone, WGMonolithTheme.Seam) };
        var column = Column();
        column.Margin = new Thickness(12, 8, 12, 10);
        body.AddChild(column);
        ContentsContainer.AddChild(body);

        _chart = new WGChapterChartControl { MinSize = new Vector2(400, 330) };
        _chart.Chosen += name =>
        {
            if (_state is { MayPlan: true, Under: true, Torn: false })
                Choose(name);
        };
        column.AddChild(_chart);
        column.AddChild(_settled);

        _choosing = Column();
        column.AddChild(_choosing);
        _choosing.AddChild(Heading(Loc.GetString("wg-cathedral-chapter-feast")));
        _feast = new OptionButton { HorizontalExpand = true };
        _feast.OnItemSelected += args =>
        {
            _feast.SelectId(args.Id);
            Rule();
        };
        _choosing.AddChild(_feast);
        _choosing.AddChild(_rule);
        var forward = new Button { Text = Loc.GetString("wg-cathedral-chapter-put-forward") };
        forward.OnPressed += _ => Planned?.Invoke(new WGChapterPlan(_chosen, Feast));
        _choosing.AddChild(forward);
        _choosing.AddChild(_proposed);
        _agree = new Button { Text = Loc.GetString("wg-cathedral-chapter-agree") };
        _agree.OnPressed += _ =>
        {
            if (_state?.Proposed is { } proposed)
                Planned?.Invoke(proposed);
        };
        _choosing.AddChild(_agree);
    }

    private string? Feast => _feasts.Count > 0 ? _feasts[_feast.SelectedId] : null;

    /// <summary>Fills the window with what lies on the table now.</summary>
    public void Show(WGChapterTableState state)
    {
        var first = _state == null;
        _state = state;
        if (_feasts.Count != state.Feasts.Count + 1)
        {
            _feasts.Clear();
            _feast.Clear();
            _feasts.Add(null);
            _feast.AddItem(Loc.GetString("wg-cathedral-chapter-any-feast.menu"), 0);
            foreach (var feast in state.Feasts)
            {
                _feast.AddItem(Loc.GetString("wg-cathedral-chapter-feast-item", ("feast", FeastName(feast))), _feasts.Count);
                _feasts.Add(feast);
            }
        }

        if (first)
        {
            _feast.SelectId(Math.Max(0, _feasts.IndexOf(state.Plan.Feast)));
            _chosen = state.Plan.World;
        }

        _chart.Places = state.Places;
        _chart.Pinned = state.Plan.World;
        _chart.Proposed = state.Proposed?.World;
        _chart.Torn = state.Torn;
        _chart.Picks = _chosen;
        _settled.Text = Loc.GetString(state.Torn ? "wg-cathedral-chapter-is-torn" : !state.Under ? "wg-cathedral-chapter-is-up"
            : state.Plan == default ? "wg-cathedral-chapter-unplanned" : "wg-cathedral-chapter-plan", ("world", WorldName(state.Plan.World)), ("feast", FeastName(state.Plan.Feast)));
        _choosing.Visible = state is { MayPlan: true, Under: true, Torn: false };
        Rule();
        Tick();
    }

    private void Choose(string? name)
    {
        _chosen = _chosen == name ? null : name;
        _chart.Picks = _chosen;
        Rule();
    }

    /// <summary>What is chosen now, and what that feast means.</summary>
    private void Rule()
    {
        var text = Loc.GetString("wg-cathedral-chapter-chosen", ("world", WorldName(_chosen)), ("feast", FeastName(Feast)));
        if (Feast is { } id && _proto.TryIndex<WGCathedralFeastPrototype>(id, out var feast))
            text += " " + Loc.GetString(feast.Announce);
        _rule.SetMessage(text, defaultColor: WGMonolithTheme.Bone);
    }

    private string FeastName(string? id)
    {
        return id != null && _proto.TryIndex<WGCathedralFeastPrototype>(id, out var feast) ? Loc.GetString(feast.Name) : Loc.GetString("wg-cathedral-chapter-any-feast");
    }

    private static string WorldName(string? name)
    {
        return name ?? Loc.GetString("wg-cathedral-chapter-anywhere");
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Tick();
    }

    private void Tick()
    {
        var left = (_state?.Until ?? TimeSpan.Zero) - _timing.CurTime;
        var lies = _state?.Proposed != null && left > TimeSpan.Zero;
        _proposed.Visible = _agree.Visible = lies;
        if (_state?.Proposed is { } plan && lies)
            _proposed.Text = Loc.GetString("wg-cathedral-chapter-proposed", ("name", _state.By ?? string.Empty), ("world", WorldName(plan.World)),
                ("feast", FeastName(plan.Feast)), ("seconds", (int) Math.Ceiling(left.TotalSeconds)));
    }
}

/// <summary>The sector as it is drawn on the chart, with a pin in what is settled. A click picks a world.</summary>
public sealed partial class WGChapterChartControl : Control
{
    private static readonly Color Paper = Color.FromHex("#bea880"), Rim = Color.FromHex("#5a3f28"), Ink = Color.FromHex("#6b4c30"), Star = Color.FromHex("#1a1420"),
        Wax = Color.FromHex("#6a4fc0"), Red = Color.FromHex("#7d2430");

    /// <summary>Pixels from a world within which a click is meant for it.</summary>
    private const float Reach = 18f;

    [Dependency] private IResourceCache _cache = default!;

    public event Action<string?>? Chosen;

    public List<WGChapterPlace> Places = new();
    public string? Pinned, Proposed, Picks;
    public bool Torn;

    private readonly Font _font;

    public WGChapterChartControl()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Stop;
        _font = new VectorFont(_cache.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Regular.ttf"), 9);
    }

    private float Scale => Places.Count == 0 ? 1f : (Math.Min(PixelSize.X, PixelSize.Y) / 2f - 26f * UIScale) / Math.Max(1f, Places.Max(place => new Vector2(place.X, place.Y).Length()));

    /// <summary>Where a world is drawn. North is up.</summary>
    private Vector2 At(WGChapterPlace place)
    {
        return PixelSize / 2f + new Vector2(place.X, -place.Y) * Scale;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        handle.DrawRect(PixelSizeBox, Rim);
        handle.DrawRect(new UIBox2(Vector2.One * 3f * UIScale, PixelSize - Vector2.One * 3f * UIScale), Paper);
        var middle = PixelSize / 2f;
        foreach (var place in Places)
        {
            handle.DrawCircle(middle, (At(place) - middle).Length(), Ink.WithAlpha(0.45f), false);
        }

        handle.DrawCircle(middle, 7f * UIScale, Star);
        foreach (var place in Places)
        {
            var at = At(place);
            handle.DrawCircle(at, 5f * UIScale, Rim);
            handle.DrawCircle(at, 3.5f * UIScale, place.Name == Picks ? Wax : Ink);
            if (place.Name == Picks)
                handle.DrawCircle(at, 10f * UIScale, Wax, false);
            if (place.Name == Proposed)
                handle.DrawCircle(at, 13f * UIScale, Red, false);
            if (place.Name == Pinned)
            {
                handle.DrawLine(at, at - new Vector2(0f, 14f * UIScale), Rim);
                handle.DrawCircle(at - new Vector2(0f, 14f * UIScale), 4f * UIScale, Red);
            }

            var size = handle.GetDimensions(_font, place.Name, UIScale);
            var text = at + new Vector2(-size.X / 2f, 7f * UIScale);
            text.X = Math.Clamp(text.X, 6f * UIScale, Math.Max(6f * UIScale, PixelSize.X - size.X - 6f * UIScale));
            handle.DrawString(_font, text, place.Name, UIScale, Rim);
        }

        if (!Torn)
            return;

        // Two halves that no longer meet.
        var gap = new Random(5);
        var x = middle.X;
        for (var y = 0f; y < PixelSize.Y; y += 6f * UIScale)
        {
            x += (gap.NextSingle() - 0.5f) * 14f * UIScale;
            handle.DrawRect(new UIBox2(x, y, x + 16f * UIScale, y + 6f * UIScale), WGMonolithTheme.Stone);
        }
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick || Places.Count == 0)
            return;

        var near = Places.MinBy(place => (At(place) - args.RelativePixelPosition).LengthSquared());
        if ((At(near) - args.RelativePixelPosition).Length() <= Reach * UIScale)
            Chosen?.Invoke(near.Name);
        args.Handle();
    }
}
