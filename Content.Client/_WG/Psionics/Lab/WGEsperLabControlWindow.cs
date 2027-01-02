using System.Numerics;
using System.Linq;
using Deck = Content.Client._WG.CombatConsole.WGInstrumentTheme;
using Content.Client._WG.Psionics.Academy;
using Content.Client.Resources;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Psionics.Academy;
using Content.Shared._WG.Psionics.Lab;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Lab;

/// <summary>
/// The lab control console: the room's plan and machines, the trials, the subject's report, the log and the Espers' register.
/// Everything shown comes from the console's state; the window only keeps which tab is open and a containment press waiting
/// to be sure.
/// </summary>
public sealed class WGEsperLabControlWindow : FancyWindow
{
    private static Color Dim => Deck.Skin.TextMuted;
    private static Color Good => Deck.Skin.Good;
    private static Color Warn => Deck.Skin.Caution;
    private static Color Bad => Deck.Skin.Danger;
    private const float SureSeconds = 3f;

    /// <summary>Raised with a message for the console.</summary>
    public event Action<BoundUserInterfaceMessage>? OnSend;

    private readonly WGEsperLabPlan _plan;
    private readonly Label _noise = new();
    private readonly Dictionary<WGEsperInterferenceLevel, Button> _interference = new();
    private readonly Label _generators = new() { FontColorOverride = Dim };
    private readonly Dictionary<WGEsperLabLights, Button> _lights = new();
    private readonly Label _doors = new() { FontColorOverride = Dim };
    private readonly Button _doorsOpen;
    private readonly Button _doorsShut;
    private readonly Label _coil = new() { FontColorOverride = Dim };
    private readonly Button _coilOn;
    private readonly Button _coilOff;
    private readonly Label _floor = new() { FontColorOverride = Dim };
    private readonly Button _floorOn;
    private readonly Button _floorOff;
    private readonly Button _contain;

    private readonly OptionButton _subject = new() { HorizontalExpand = true };
    private WGEsperLabPerson[]? _choices;
    private readonly List<NetEntity> _people = new();
    private readonly BoxContainer _pages = Deck.Column();
    private readonly ButtonGroup _pageButtons = new();
    private readonly Dictionary<int, Button> _levels = new();
    private readonly Label _plates = new() { FontColorOverride = Dim };
    private readonly List<Button> _starts = new();
    private readonly Label _running = new();
    private readonly Label _step = new() { FontColorOverride = Dim };
    private readonly Label _round = new();
    private readonly ProgressBar _clock = new() { MinValue = 0f, MaxValue = 1f, MinHeight = 14, Margin = new Thickness(0, 4) };
    private readonly Button _stop;

    private readonly BoxContainer _report = Column();
    private readonly Button _print;
    private readonly BoxContainer _log = Column();
    private readonly WGEsperRegisterPage _register = new();

    private bool _contained;
    private float _sure;
    private int _difficulty = 1;
    private string _logged = string.Empty;
    private string _reported = string.Empty;

    public WGEsperLabControlWindow()
    {
        Title = Loc.GetString("wg-esper-control-title");
        MinSize = new Vector2(808, 596);
        Deck.FitWindow(this, new Vector2(968, 636));
        Resizable = true;
        var tabs = Deck.Row();
        _pages.VerticalExpand = true;
        var stack = Deck.Column(tabs, _pages);
        stack.Margin = new Thickness(8);
        ContentsContainer.AddChild(stack);

        // Room
        var room = Row();
        var font = IoCManager.Resolve<IResourceCache>().GetFont(Deck.Skin.MenuFonts, 10);
        _plan = new WGEsperLabPlan(font);
        _plan.HorizontalExpand = true;
        _plan.VerticalExpand = true;
        var left = Column();
        left.HorizontalExpand = true;
        left.AddChild(_plan);
        left.VerticalExpand = true;
        // The legend shows each mark lit, as it looks when there is something to see.
        var legend = new GridContainer { Columns = 2, HorizontalExpand = true };
        foreach (var (device, lit) in new[]
                 {
                     (WGEsperLabDevice.Console, (byte) 0), (WGEsperLabDevice.Plate, (byte) WGEsperPlateState.Armed),
                     (WGEsperLabDevice.Generator, (byte) WGEsperInterferenceLevel.Suppress), (WGEsperLabDevice.Door, (byte) 1),
                     (WGEsperLabDevice.Lamp, (byte) WGEsperLabLights.Normal), (WGEsperLabDevice.Coil, (byte) 1),
                     (WGEsperLabDevice.Subject, (byte) 0),
                 })
        {
            legend.AddChild(new WGEsperLabPlanKey(_plan, font, device, lit));
        }

        left.AddChild(legend);
        left.AddChild(Deck.Label("wg-esper-plan-hint", Deck.Muted));
        var plan = Deck.Panel("wg-esper-plan-heading", left, true, padding: 8);
        room.AddChild(plan);

        var right = Column();
        right.VerticalExpand = true;
        var controls = Deck.Panel("wg-esper-control-heading", right, true, padding: 10);
        controls.HorizontalExpand = false;
        controls.SetWidth = 412;
        room.AddChild(controls);

        var noise = Row();
        noise.AddChild(new Label { Text = Loc.GetString("wg-esper-control-noise"), HorizontalExpand = true });
        noise.AddChild(_noise);
        right.AddChild(noise);

        Head(right, "wg-esper-control-interference", _generators);
        var interference = Row();
        var group = new ButtonGroup();
        foreach (var level in Enum.GetValues<WGEsperInterferenceLevel>())
        {
            var key = level.ToString().ToLowerInvariant();
            _interference[level] = Choice(interference, group, $"wg-esper-interference-name-{key}", $"wg-esper-interference-{key}-tip",
                () => OnSend?.Invoke(new WGEsperLabInterferenceMessage(level)));
        }

        right.AddChild(interference);

        Head(right, "wg-esper-control-lights", null);
        var lights = Row();
        group = new ButtonGroup();
        foreach (var light in Enum.GetValues<WGEsperLabLights>())
        {
            _lights[light] = Choice(lights, group, $"wg-esper-control-lights-{light.ToString().ToLowerInvariant()}", null,
                () => OnSend?.Invoke(new WGEsperLabLightsMessage(light)));
        }

        _lights[WGEsperLabLights.Emergency].MinWidth = 116;
        right.AddChild(lights);

        Head(right, "wg-esper-control-doors", _doors);
        var doors = Row();
        _doorsOpen = Press(doors, "wg-esper-control-doors-open", () => OnSend?.Invoke(new WGEsperLabDoorsMessage(false)));
        _doorsShut = Press(doors, "wg-esper-control-doors-shut", () => OnSend?.Invoke(new WGEsperLabDoorsMessage(true)));
        right.AddChild(doors);

        Head(right, "wg-esper-control-coil", _coil);
        var coil = Row();
        group = new ButtonGroup();
        _coilOn = Choice(coil, group, "wg-esper-control-on", null, () => OnSend?.Invoke(new WGEsperLabCoilMessage(true)));
        _coilOff = Choice(coil, group, "wg-esper-control-off", null, () => OnSend?.Invoke(new WGEsperLabCoilMessage(false)));
        right.AddChild(coil);

        Head(right, "wg-esper-control-floor", _floor);
        var floor = Row();
        group = new ButtonGroup();
        _floorOn = Choice(floor, group, "wg-esper-control-on", "wg-esper-control-floor-tip", () => OnSend?.Invoke(new WGEsperLabFloorMessage(true)));
        _floorOff = Choice(floor, group, "wg-esper-control-off", null, () => OnSend?.Invoke(new WGEsperLabFloorMessage(false)));
        right.AddChild(floor);

        right.AddChild(new Control { VerticalExpand = true });
        _contain = new Button { Text = Loc.GetString("wg-esper-control-contain"), ToolTip = Loc.GetString("wg-esper-control-contain-tip"), MinHeight = 34 };
        _contain.StyleClasses.Add("Caution");
        _contain.AddStyleClass("WgNativeStyle");
        _contain.OnPressed += _ => Contain();
        right.AddChild(_contain);
        Tab(tabs, room, "wg-esper-control-tab-room");

        // Trials
        var trials = Column();
        var who = Row();
        who.AddChild(new Label { Text = Loc.GetString("wg-esper-control-subject"), MinWidth = 80 });
        who.AddChild(_subject);
        _subject.OnItemSelected += args =>
        {
            _subject.SelectId(args.Id);
            OnSend?.Invoke(new WGEsperLabSubjectMessage(args.Id <= 0 || args.Id > _people.Count ? null : _people[args.Id - 1]));
        };
        trials.AddChild(who);

        var hard = Row();
        hard.Margin = new Thickness(0, 6);
        hard.AddChild(new Label { Text = Loc.GetString("wg-esper-control-difficulty"), MinWidth = 80 });
        group = new ButtonGroup();
        for (var i = 1; i <= 3; i++)
        {
            var level = i;
            var button = new Button { Text = i.ToString(), ToggleMode = true, Group = group, MinWidth = 40, Pressed = i == 1 };
            button.OnPressed += _ => _difficulty = level;
            _levels[i] = button;
            hard.AddChild(button);
        }

        hard.AddChild(new Control { HorizontalExpand = true });
        hard.AddChild(_plates);
        trials.AddChild(hard);

        foreach (var (kind, key) in new[]
                 {
                     (WGEsperTrialKind.Stillness, "wg-esper-trial-stillness"),
                     (WGEsperTrialKind.BlindPlate, "wg-esper-trial-blind"),
                     (WGEsperTrialKind.ControlledCast, "wg-esper-trial-cast"),
                 })
        {
            var row = Row();
            row.Margin = new Thickness(0, 6, 0, 0);
            row.AddChild(new Label { Text = Loc.GetString(key), StyleClasses = { "LabelHeading" }, HorizontalExpand = true });
            var start = new Button { Text = Loc.GetString("wg-esper-control-start"), MinWidth = 90 };
            start.OnPressed += _ => OnSend?.Invoke(new WGEsperLabTrialMessage(kind, _difficulty));
            _starts.Add(start);
            row.AddChild(start);
            trials.AddChild(row);
            var desc = new RichTextLabel();
            desc.SetMessage(Loc.GetString($"{key}-desc"), Dim);
            trials.AddChild(desc);
        }

        trials.AddChild(new Control { VerticalExpand = true });
        trials.AddChild(_running);
        trials.AddChild(_step);
        trials.AddChild(_clock);
        var foot = Row();
        _round.HorizontalExpand = true;
        foot.AddChild(_round);
        _stop = Press(foot, "wg-esper-control-stop", () => OnSend?.Invoke(new WGEsperLabTrialMessage(null, _difficulty)));
        _stop.HorizontalExpand = false;
        _stop.MinWidth = 180;
        trials.AddChild(foot);
        Tab(tabs, Deck.Scroll(trials), "wg-esper-control-tab-trials");

        // Subject
        var subject = Column();
        var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
        _report.HorizontalExpand = true;
        scroll.AddChild(_report);
        subject.AddChild(scroll);
        _print = Press(subject, "wg-esper-control-print", () => OnSend?.Invoke(new WGEsperLabPrintMessage()));
        Tab(tabs, subject, "wg-esper-control-tab-subject");

        // Log
        var logs = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
        _log.HorizontalExpand = true;
        logs.AddChild(_log);
        Tab(tabs, logs, "wg-esper-control-tab-log");

        // Register
        _register.OnSend += message => OnSend?.Invoke(message);
        Tab(tabs, _register, "wg-esper-control-tab-register", _register.Turn);
        Deck.Install(stack);
    }

    private static BoxContainer Row()
    {
        return Deck.Row();
    }

    private static BoxContainer Column()
    {
        return Deck.Column();
    }

#if DEBUG
    private readonly List<(Button Button, Control Page)> _reviewTabs = new();

    internal void PreviewPage(int index)
    {
        var (button, page) = _reviewTabs[index];
        button.Pressed = true;
        ShowPage(page);
    }
#endif

    private void ShowPage(Control page)
    {
        foreach (var child in _pages.Children)
            child.Visible = child == page;
    }

    private void Tab(BoxContainer tabs, Control page, string title, Action? opened = null)
    {
        page.VerticalExpand = true;
        page.HorizontalExpand = true;
        page.Visible = _pages.ChildCount == 0;
        _pages.AddChild(page);
        var button = new Button
        {
            Text = Loc.GetString(title),
            ToggleMode = true,
            Group = _pageButtons,
            HorizontalExpand = true,
            Pressed = page.Visible,
        };
        button.OnPressed += _ =>
        {
            ShowPage(page);
            opened?.Invoke();
        };
#if DEBUG
        _reviewTabs.Add((button, page));
#endif
        tabs.AddChild(button);
    }

    /// <summary>A section's name, with what the console found for it on the right.</summary>
    private static void Head(BoxContainer into, string title, Label? found)
    {
        var row = Row();
        row.Margin = new Thickness(0, 5, 0, 0);
        row.AddChild(new Label { Text = Loc.GetString(title), FontColorOverride = Deck.Accent, HorizontalExpand = true });
        if (found != null)
            row.AddChild(found);
        into.AddChild(row);
    }

    private static Button Choice(BoxContainer into, ButtonGroup group, string text, string? tip, Action act)
    {
        var button = new Button { Text = Loc.GetString(text), ToggleMode = true, Group = group, HorizontalExpand = true };
        if (tip != null)
            button.ToolTip = Loc.GetString(tip);
        button.OnPressed += _ => act();
        into.AddChild(button);
        return button;
    }

    private static Button Press(BoxContainer into, string text, Action act)
    {
        var button = new Button { Text = Loc.GetString(text), HorizontalExpand = true };
        button.OnPressed += _ => act();
        into.AddChild(button);
        return button;
    }

    /// <summary>Containment takes two presses; lifting it takes one.</summary>
    private void Contain()
    {
        if (_contained)
        {
            OnSend?.Invoke(new WGEsperLabContainMessage(false));
            return;
        }

        if (_sure > 0f)
        {
            _sure = 0f;
            OnSend?.Invoke(new WGEsperLabContainMessage(true));
            return;
        }

        _sure = SureSeconds;
        _contain.Text = Loc.GetString("wg-esper-control-contain-sure");
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_sure <= 0f)
            return;

        _sure -= args.DeltaSeconds;
        if (_sure <= 0f)
            _contain.Text = Loc.GetString(_contained ? "wg-esper-control-contain-lift" : "wg-esper-control-contain");
    }

    public void UpdateState(WGEsperLabControlState state)
    {
        _contained = state.Contained;
        if (_contained)
            _sure = 0f;
        if (_sure <= 0f)
            _contain.Text = Loc.GetString(_contained ? "wg-esper-control-contain-lift" : "wg-esper-control-contain");

        _plan.Show(state.Plan, SubjectName(state));
        _noise.Text = Loc.GetString($"wg-esper-control-band-{state.Band}");
        _noise.FontColorOverride = state.Band <= 1 ? Good : state.Band == 2 ? Warn : Bad;

        _generators.Text = state.Generators == 0
            ? Loc.GetString("wg-esper-control-interference-none")
            : Loc.GetString("wg-esper-control-interference-count", ("live", state.GeneratorsLive), ("all", state.Generators));
        foreach (var (level, button) in _interference)
        {
            button.Pressed = level == state.Interference;
            button.Disabled = state.Contained || state.Generators == 0;
        }

        foreach (var (light, button) in _lights)
        {
            button.Pressed = light == state.Lights;
            button.Disabled = state.Lamps == 0;
        }

        _doors.Text = state.Doors == 0
            ? Loc.GetString("wg-esper-control-doors-none")
            : Loc.GetString("wg-esper-control-doors-count", ("shut", state.DoorsShut), ("all", state.Doors));
        _doorsOpen.Disabled = state.Contained || state.DoorsShut == 0;
        _doorsShut.Disabled = state.Contained || state.DoorsShut == state.Doors;

        _coil.Text = state.Coils == 0 ? Loc.GetString("wg-esper-control-coil-none") : string.Empty;
        _coilOn.Pressed = state.CoilOn;
        _coilOff.Pressed = !state.CoilOn;
        _coilOn.Disabled = _coilOff.Disabled = state.Coils == 0;

        _floor.Text = !state.HasFloor
            ? Loc.GetString("wg-esper-control-floor-none")
            : state.FloorFeels > 0
                ? Loc.GetString("wg-esper-control-floor-feels", ("count", state.FloorFeels))
                : Loc.GetString("wg-esper-control-floor-quiet");
        _floorOn.Pressed = state.FloorOn;
        _floorOff.Pressed = !state.FloorOn;
        _floorOn.Disabled = _floorOff.Disabled = !state.HasFloor;

        UpdateTrials(state);
        UpdateReport(state);
        UpdateLog(state);
    }

    /// <summary>The register, which the console sends each reader on their own.</summary>
    public void UpdateRegister(WGEsperRegisterMessage message)
    {
        _register.Update(message);
    }

    /// <summary>The walls round the console, which the client can see for itself.</summary>
    public void ShowRoom(Dictionary<Vector2i, WGEsperLabCell> cells, Vector2 corner)
    {
        _plan.ShowRoom(cells, corner);
    }

    private static string SubjectName(WGEsperLabControlState state)
    {
        foreach (var person in state.People)
        {
            if (person.Entity == state.Subject)
                return person.Name;
        }

        return Loc.GetString("wg-esper-control-subject-none");
    }

    private void UpdateTrials(WGEsperLabControlState state)
    {
        // Keep the picker open while the timer and room telemetry refresh.
        if (_choices == null || !_choices.SequenceEqual(state.People))
        {
            _choices = state.People.ToArray();
            _people.Clear();
            _subject.Clear();
            _subject.AddItem(Loc.GetString("wg-esper-control-subject-none"), 0);
            foreach (var person in _choices)
            {
                _people.Add(person.Entity);
                _subject.AddItem(person.Name, _people.Count);
            }
        }

        _subject.SelectId(state.Subject is { } selected ? _people.IndexOf(selected) + 1 : 0);
        _plates.Text = Loc.GetString("wg-esper-control-plates", ("count", state.Plates));
        foreach (var start in _starts)
        {
            start.Disabled = state.Trial != null || state.Subject == null || state.Plates == 0 || state.Contained;
        }

        foreach (var button in _levels.Values)
        {
            button.Disabled = state.Trial != null;
        }

        _stop.Disabled = state.Trial == null;
        _clock.Visible = state.Trial is { Total: > 0f };
        if (state.Trial is not { } trial)
        {
            _running.Text = Loc.GetString("wg-esper-control-no-trial");
            _step.Text = string.Empty;
            _round.Text = string.Empty;
            return;
        }

        var name = trial.Kind switch
        {
            WGEsperTrialKind.Stillness => "wg-esper-trial-stillness",
            WGEsperTrialKind.BlindPlate => "wg-esper-trial-blind",
            _ => "wg-esper-trial-cast",
        };
        _running.Text = Loc.GetString("wg-esper-control-running", ("trial", Loc.GetString(name)), ("name", trial.Subject));
        _step.Text = trial.Step;
        _round.Text = trial.Rounds > 1
            ? Loc.GetString("wg-esper-control-round", ("round", trial.Round), ("rounds", trial.Rounds), ("hits", trial.Hits))
            : string.Empty;
        if (trial.Total > 0f)
            _clock.Value = Math.Clamp(trial.Left / trial.Total, 0f, 1f);
    }

    private void UpdateReport(WGEsperLabControlState state)
    {
        _print.Disabled = state.Subject == null;
        var text = string.Join("\n", state.Report);
        if (_reported == text && _report.ChildCount > 0)
            return;

        _reported = text;
        _report.RemoveAllChildren();
        if (state.Report.Count == 0)
        {
            _report.AddChild(new Label { Text = Loc.GetString("wg-esper-control-pick"), FontColorOverride = Dim });
            return;
        }

        for (var i = 0; i < state.Report.Count; i++)
        {
            _report.AddChild(Line(state.Report[i], i == 0 ? null : Dim));
        }
    }

    private void UpdateLog(WGEsperLabControlState state)
    {
        var text = string.Join("\n", state.Log);
        if (_logged == text && _log.ChildCount > 0)
            return;

        _logged = text;
        _log.RemoveAllChildren();
        if (state.Log.Count == 0)
        {
            _log.AddChild(new Label { Text = Loc.GetString("wg-esper-control-log-empty"), FontColorOverride = Dim });
            return;
        }

        foreach (var line in state.Log)
        {
            _log.AddChild(Line(line, Dim));
        }
    }

    /// <summary>A line that wraps. Set as plain text, since it can hold a character's name.</summary>
    private static Control Line(string text, Color? colour)
    {
        var line = new RichTextLabel { Margin = new Thickness(0, 1) };
        line.SetMessage(text, colour);
        return line;
    }
}
