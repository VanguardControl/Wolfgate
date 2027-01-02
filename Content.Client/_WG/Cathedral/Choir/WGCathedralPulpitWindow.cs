using System.Numerics;
using Content.Client._WG.Remade;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Cathedral.Choir;
using Content.Shared._WG.Cathedral.Land;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using static Content.Client._WG.Cathedral.Choir.WGChoirWindows;

namespace Content.Client._WG.Cathedral.Choir;

/// <summary>What the Choir know at the pulpit: the chapels, who is left, and where something was heard; and what they can do about it.</summary>
public sealed partial class WGCathedralPulpitWindow : FancyWindow
{
    /// <summary>Asks for the squads to go to a chapel, or to the church when null, or for half of them to search there.</summary>
    public event Action<WGCathedralChapelKind?, bool>? Sent;

    /// <summary>Asks for everybody to be called in, or let out again.</summary>
    public event Action? CalledIn;

    /// <summary>Asks to begin the sermon.</summary>
    public event Action? Preached;

    [Dependency] private IGameTiming _timing = default!;

    private readonly Label _strength = Line(string.Empty);
    private readonly Label _pews = Line(string.Empty);
    private readonly Label _wait = Line(string.Empty, WGMonolithTheme.Ash);
    private readonly Label _called = Line(string.Empty, WGMonolithTheme.Ash);
    private readonly Label _sermonLeft = Line(string.Empty, WGMonolithTheme.Ash);
    private readonly BoxContainer _places;
    private readonly BoxContainer _noises;
    private readonly Button _preach;
    private readonly Button _callIn;
    private readonly List<Button> _send = new();
    private WGCathedralPulpitState? _state;

    public WGCathedralPulpitWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("wg-cathedral-pulpit-title");
        SetSize = new Vector2(480, 740);
        var body = new PanelContainer { VerticalExpand = true, PanelOverride = WGMonolithTheme.Panel(WGMonolithTheme.Stone, WGMonolithTheme.Seam) };
        var column = Column();
        column.Margin = new Thickness(12, 6, 12, 10);
        body.AddChild(column);
        ContentsContainer.AddChild(body);

        column.AddChild(_strength);
        column.AddChild(_pews);
        column.AddChild(Heading(Loc.GetString("wg-cathedral-pulpit-send")));
        (var places, _places) = Slab();
        column.AddChild(places);
        column.AddChild(_wait);
        column.AddChild(Heading(Loc.GetString("wg-cathedral-pulpit-people")));
        var calls = new RichTextLabel();
        calls.SetMessage(Loc.GetString("wg-cathedral-pulpit-people-text"), defaultColor: WGMonolithTheme.Bone);
        column.AddChild(calls);
        _callIn = new Button();
        _callIn.OnPressed += _ => CalledIn?.Invoke();
        column.AddChild(_callIn);
        column.AddChild(_called);
        column.AddChild(Heading(Loc.GetString("wg-cathedral-pulpit-heard")));
        (var noises, _noises) = Slab();
        column.AddChild(noises);
        column.AddChild(Heading(Loc.GetString("wg-cathedral-pulpit-sermon")));
        var about = new RichTextLabel();
        about.SetMessage(Loc.GetString("wg-cathedral-pulpit-sermon-text"), defaultColor: WGMonolithTheme.Bone);
        column.AddChild(about);
        _preach = new Button { Text = Loc.GetString("wg-cathedral-pulpit-preach") };
        _preach.OnPressed += _ => Preached?.Invoke();
        column.AddChild(_preach);
        column.AddChild(_sermonLeft);
    }

    /// <summary>Fills the window with what is known now.</summary>
    public void Show(WGCathedralPulpitState state)
    {
        _state = state;
        _strength.Text = Loc.GetString("wg-cathedral-pulpit-beadles", ("left", state.Beadles), ("most", state.Mustered));
        _pews.Text = Loc.GetString("wg-cathedral-pulpit-pews", ("seated", state.Seated), ("seats", state.Seats));
        // The buttons stay as long as the list does, so that one isn't taken away under somebody's finger.
        if (_places.ChildCount != state.Chapels.Count + 1)
            Build(state);

        for (var i = 0; i < state.Chapels.Count; i++)
        {
            var chapel = state.Chapels[i];
            var label = (Label) _places.GetChild(i + 1).GetChild(1);
            label.Text = Loc.GetString($"wg-cathedral-pulpit-{chapel.State.ToString().ToLowerInvariant()}", ("left", chapel.Left), ("parts", chapel.Parts));
            label.FontColorOverride = chapel.State switch
            {
                WGPulpitChapelState.Broken => WGMonolithTheme.Ember,
                WGPulpitChapelState.Turned => Color.FromHex("#ffd27a"),
                _ => chapel.Left < chapel.Parts ? WGMonolithTheme.Glow : WGMonolithTheme.Ash,
            };
        }

        _noises.RemoveAllChildren();
        foreach (var noise in state.Noises)
        {
            var loud = noise.Amount >= 100f ? "most" : noise.Amount >= 40f ? "more" : "some";
            _noises.AddChild(Line(Loc.GetString($"wg-cathedral-pulpit-noise-{loud}", ("place", Place(noise.Near)))));
        }

        if (state.Noises.Count == 0)
            _noises.AddChild(Line(Loc.GetString("wg-cathedral-pulpit-quiet"), WGMonolithTheme.Ash));
        Tick();
    }

    private void Build(WGCathedralPulpitState state)
    {
        _places.RemoveAllChildren();
        _send.Clear();
        Add(null);
        foreach (var chapel in state.Chapels)
        {
            Add(chapel.Kind);
        }
    }

    private void Add(WGCathedralChapelKind? kind)
    {
        var row = Row();
        row.AddChild(new Label { Text = Place(kind), MinWidth = 120, FontColorOverride = WGMonolithTheme.Bone });
        row.AddChild(Line(string.Empty, WGMonolithTheme.Ash));
        Order("wg-cathedral-pulpit-send-here", false);
        Order("wg-cathedral-pulpit-search-here", true);
        _places.AddChild(row);

        void Order(string text, bool search)
        {
            var send = new Button { Text = Loc.GetString(text), MinWidth = 76 };
            send.OnPressed += _ => Sent?.Invoke(kind, search);
            row.AddChild(send);
            _send.Add(send);
        }
    }

    private static string Place(WGCathedralChapelKind? kind)
    {
        return Loc.GetString($"wg-cathedral-place-{kind?.ToString().ToLowerInvariant() ?? "church"}");
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Tick();
    }

    /// <summary>The two clocks: when the squads can be sent again, and how long is left of a sermon.</summary>
    private void Tick()
    {
        if (_state is not { } state)
            return;

        var wait = state.Next - _timing.CurTime;
        var waits = wait > TimeSpan.Zero;
        _wait.Text = waits ? Loc.GetString("wg-cathedral-pulpit-wait", ("seconds", (int) Math.Ceiling(wait.TotalSeconds))) : Loc.GetString("wg-cathedral-pulpit-ready");
        foreach (var send in _send)
        {
            send.Disabled = waits;
        }

        var isIn = (state.CalledIn ?? TimeSpan.Zero) - _timing.CurTime;
        var again = state.NextCall - _timing.CurTime;
        _callIn.Text = Loc.GetString(isIn > TimeSpan.Zero ? "wg-cathedral-pulpit-let-them-out" : "wg-cathedral-pulpit-call-in");
        _callIn.Disabled = isIn <= TimeSpan.Zero && again > TimeSpan.Zero;
        _called.Text = isIn > TimeSpan.Zero ? Loc.GetString("wg-cathedral-pulpit-in-for", ("time", isIn.ToString("m\\:ss")))
            : again > TimeSpan.Zero ? Loc.GetString("wg-cathedral-pulpit-call-again", ("time", again.ToString("m\\:ss"))) : string.Empty;

        _preach.Disabled = state.Preached || state.Sermon != null;
        var left = (state.Sermon ?? TimeSpan.Zero) - _timing.CurTime;
        _sermonLeft.Text = left > TimeSpan.Zero ? Loc.GetString("wg-cathedral-pulpit-left", ("seconds", (int) Math.Ceiling(left.TotalSeconds)))
            : state.Preached ? Loc.GetString("wg-cathedral-pulpit-preached") : string.Empty;
    }
}
