using System.Numerics;
using Content.Client._WG.CombatConsole;
using Deck = Content.Client._WG.CombatConsole.WGInstrumentTheme;
using Content.Client._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Psionics.Perception;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Wheel;

/// <summary>
/// The Esper's instruments: a field plot, their powers, growth and settings. It is a normal Wolfgate window, so the standard
/// pop-out control can host it on a second display, and it goes on working while their eyes are shut.
/// </summary>
public sealed partial class WGEsperWindow : DefaultWindow
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IEntityManager _entities = default!;

    private readonly WGPsionicWheelSystem _system;
    private readonly WGPsionicLookSystem _look;
    private readonly WGPsionicWheelSettings _colour;
    private readonly WGPsionicWheelView _view = new();
    private readonly Label _state = new() { HorizontalExpand = true, ClipText = true };
    private readonly RichTextLabel _warningText = new();
    private readonly PanelContainer _warning = new() { Visible = false, HorizontalExpand = true };
    private readonly Button _sense = new() { ToggleMode = true, MinWidth = 143 };
    private readonly Button _sweep = new() { MinWidth = 80 };
    private readonly Button _eyes = new() { ToggleMode = true, MinWidth = 143 };
    private readonly Label _contact = new() { HorizontalExpand = true, ClipText = true };
    private readonly Label _bearing = new();
    private readonly WGFieldPlot _plot;
#if DEBUG
    private readonly Button _northButton;
    internal void PreviewNorth()
    {
        _northButton.Pressed = true;
        _plot.NorthUp = true;
    }
#endif
    private readonly List<(Button Button, string Key, WGFieldBand Band)> _filters = new();
    private readonly Label _air = new();
    private readonly Label _body = new();
    private readonly InterferenceMeter _meter = new();
    private readonly Label _reading = new();
    private readonly Label _rank = new();
    private readonly Label _growth = new();
    private readonly Label _disciplines = new();
    private readonly BoxContainer _powers = Column();
    private readonly BoxContainer _field = Column();
    private readonly BoxContainer _profile = Column();
    private readonly BoxContainer _setup = Column();
    private readonly BoxContainer _list = Column();
    private readonly Label _assignment = new();
    private readonly Button[] _slots = new Button[4];
    private readonly List<(CheckBox Box, CVarDef<bool> Variable)> _preferences = new();
    private readonly List<Button> _tabs = new();
    private readonly List<Button> _orientations = new();
    private readonly List<string> _known = new();
    private string? _warned;
    private (WGEsperInterferenceLevel Jam, bool Carried) _listed;
    private int _slot;
    private float _refresh;

    /// <summary>The Powers rows are columns, so a long name never pushes the switches off the edge.</summary>
    private const float NameWidth = 200f;
    private const float CostWidth = 48f;
    private const float KeyWidth = 96f;

    public WGEsperWindow(WGPsionicWheelSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _look = _entities.System<WGPsionicLookSystem>();
        _colour = new WGPsionicWheelSettings(system);
        Title = Loc.GetString("wg-field-title");
        MinSize = new Vector2(492, 480);
        Deck.FitWindow(this, new Vector2(616, 873));
        Resizable = true;

        var stack = Column();
        stack.Margin = new Thickness(7);
        _state.FontColorOverride = Deck.Cream;
        _sense.OnPressed += _ => _system.Activate("WGPsionicLook");
        _sweep.Text = Loc.GetString("wg-plot-pulse");
        _sweep.OnPressed += _ => _look.Pulse();
        stack.AddChild(Deck.Row(_state, _sense, _sweep));
        _warning.PanelOverride = Deck.Face(Deck.Red.WithAlpha(0.18f), Deck.Red, 6);
        _warning.AddChild(_warningText);
        stack.AddChild(_warning);
        var tabs = Row();
        var group = new ButtonGroup();
        foreach (var (label, page) in new[]
        {
            ("wg-field-tab-sense", _field), ("wg-field-tab-powers", _powers),
            ("wg-field-tab-growth", _profile), ("wg-field-tab-settings", _setup),
        })
        {
            page.Visible = page == _field;
            var button = new Button
            {
                Text = Loc.GetString(label), ToggleMode = true, Group = group,
                Pressed = page.Visible, HorizontalExpand = true,
            };
            button.OnPressed += _ =>
            {
                _field.Visible = page == _field;
                _powers.Visible = page == _powers;
                _profile.Visible = page == _profile;
                _setup.Visible = page == _setup;
                _refresh = 0;
            };
            tabs.AddChild(button);
            _tabs.Add(button);
        }

        stack.AddChild(tabs);
        var body = Column();
        body.AddChild(_field);
        body.AddChild(_powers);
        body.AddChild(_profile);
        body.AddChild(_setup);
        stack.AddChild(Deck.Scroll(body));
        Contents.AddChild(stack);

        var orientation = new ButtonGroup();
        var bearing = new Label { Text = Loc.GetString("wg-plot-title"), FontColorOverride = Deck.Accent, HorizontalExpand = true, ClipText = true };
        var view = new Button { Text = Loc.GetString("wg-plot-view"), MinWidth = 96, ToggleMode = true, Group = orientation, Pressed = true };
        var north = new Button { Text = Loc.GetString("wg-plot-north"), MinWidth = 96, ToggleMode = true, Group = orientation };
        _plot = new WGFieldPlot(_look) { HorizontalExpand = true, VerticalExpand = true };
        view.OnPressed += _ => _plot.NorthUp = false;
        north.OnPressed += _ => _plot.NorthUp = true;
        _eyes.Text = Loc.GetString("wg-plot-eyes");
        _eyes.OnPressed += _ =>
        {
            _system.ToggleEyes();
            _refresh = 0;
        };
        _orientations.Add(view);
        _orientations.Add(north);
#if DEBUG
        _northButton = north;
#endif
        OnClose += () => _look.Trace = null;
        var bezel = new WGScreenBezel { HorizontalExpand = true, VerticalExpand = true };
        // Keep both instrument readouts visible on a short, paired client window.
        var scopeHeight = Math.Clamp(SetSize.Y - 495, 210, 383);
        bezel.AddChild(Deck.ScopeLayers(_plot, new Vector2(300, scopeHeight)));
        var plotPanel = new WGInstrumentPanel(9) { HorizontalExpand = true, VerticalExpand = true };
        var instruments = Deck.Column(Deck.Row(bearing, _eyes, view, north), bezel);
        instruments.VerticalExpand = true;
        plotPanel.AddChild(instruments);
        _field.AddChild(plotPanel);
        var modes = Row();
        _field.AddChild(modes);
        var filters = new ButtonGroup();
        foreach (var (key, band) in new[]
        {
            ("wg-field-all", WGFieldBand.All), ("wg-field-power", WGFieldBand.Power),
            ("wg-field-heat", WGFieldBand.Heat), ("wg-field-coil", WGFieldBand.Magnetic),
            ("wg-field-damage", WGFieldBand.Damage | WGFieldBand.Critical),
            ("wg-field-motion", WGFieldBand.Vibration),
        })
        {
            var select = new Button
            {
                Text = Loc.GetString(key), ToggleMode = true, Group = filters,
                HorizontalExpand = true,
            };
            if (_look.Band == band)
                select.Pressed = true;
            if (_filters.Count == 3)
            {
                modes = Row();
                _field.AddChild(modes);
            }
            select.OnPressed += _ => { _look.Band = band; _refresh = 0; };
            _filters.Add((select, key, band));
            modes.AddChild(select);
        }

        var previous = Click("wg-plot-prev", () => _plot.Step(-1));
        var next = Click("wg-plot-next", () => _plot.Step(1));
        var readout = new WGInstrumentPanel(8) { HorizontalExpand = true };
        _reading.FontColorOverride = Deck.Accent;
        _bearing.FontColorOverride = Deck.Cream;
        readout.AddChild(Deck.Column(Deck.Row(_reading, _contact, _bearing, previous, next), _air, _meter, _body));
        _field.AddChild(readout);
        _colour.AddStyleClass("WgNativeStyle");

        _powers.AddChild(Help("wg-field-bind-help"));
        var shortcuts = Row();
        var slots = new ButtonGroup();
        for (var i = 0; i < _slots.Length; i++)
        {
            var index = i;
            var button = new Button { ToggleMode = true, Group = slots, Pressed = i == 0, HorizontalExpand = true };
            button.OnPressed += _ => { _slot = index; _refresh = 0; };
            shortcuts.AddChild(button);
            _slots[i] = button;
        }
        var clear = Click("wg-field-clear", () => _system.Assign(_slot, string.Empty));
        clear.MinWidth = KeyWidth;
        shortcuts.AddChild(clear);
        _powers.AddChild(shortcuts);
        _powers.AddChild(_assignment);
        _powers.AddChild(_list);
        _profile.AddChild(_rank);
        _profile.AddChild(_disciplines);
        _profile.AddChild(_growth);
        _profile.AddChild(Help("wg-field-grow-help"));
        _setup.AddChild(Preference("wg-field-context", WGPsionicsCVars.ContextWheel));
        _setup.AddChild(Preference("wg-field-quick", WGPsionicsCVars.QuickItems));
        _setup.AddChild(Preference("wg-mind-habit-bleed.menu", WGPsionicsCVars.BleedVisual));
        _setup.AddChild(Preference("wg-mind-habit-ringing.menu", WGPsionicsCVars.RingingEars));
        _setup.AddChild(Preference("wg-field-mind", WGPsionicsCVars.Mind));
        _setup.AddChild(_colour);
        Deck.Install(stack);
    }

    // Robust removes button groups in BaseButton.ExitedTree, including on pop-out.
    protected override void EnteredTree()
    {
        base.EnteredTree();
        if (_tabs.Count == 0 || _tabs[0].Group != null)
            return;
        Rebind(_tabs);
        Rebind(_orientations);
        Rebind(_slots);
        var bands = new List<Button>();
        foreach (var (button, _, _) in _filters)
            bands.Add(button);
        Rebind(bands);
    }

    private static void Rebind(IReadOnlyList<Button> buttons)
    {
        var group = new ButtonGroup();
        var active = buttons[0];
        foreach (var button in buttons)
        {
            if (button.Pressed)
                active = button;
            button.Group = group;
        }
        active.Pressed = true;
    }

    private static BoxContainer Column() => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 6,
        HorizontalExpand = true,
    };

    private static BoxContainer Row() => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Horizontal,
        SeparationOverride = 4,
        HorizontalExpand = true,
    };

    private static Button Click(string id, Action action)
    {
        var button = new Button { Text = Loc.GetString(id) };
        button.OnPressed += _ => action();
        return button;
    }

    private static RichTextLabel Help(string key)
    {
        var hint = new RichTextLabel { MaxWidth = 420, HorizontalAlignment = HAlignment.Left };
        hint.SetMessage(FormattedMessage.FromMarkupPermissive(Loc.GetString(key), out _));
        return hint;
    }

    private CheckBox Preference(string key, CVarDef<bool> variable)
    {
        var box = new CheckBox { Text = Loc.GetString(key), Pressed = _cfg.GetCVar(variable) };
        box.OnToggled += args =>
        {
            _cfg.SetCVar(variable, args.Pressed);
            _cfg.SaveToFile();
        };
        _preferences.Add((box, variable));
        return box;
    }

    internal void ShowCurrent()
    {
        _view.Psion = _system.LocalPsion();
        _colour.Opened(_view);
        _known.Clear();
        _refresh = 0;
        RefreshReadings();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!IsOpen)
            return;
        _colour.Update(_view);
        _refresh -= args.DeltaSeconds;
        if (_refresh <= 0)
        {
            _refresh = 0.25f;
            RefreshReadings();
        }
    }

    private void RefreshReadings()
    {
        if (_system.LocalPsion() is not { } psion)
            return;

        _view.Psion = psion;
        var carried = _system.Carried;
        _state.Text = Loc.GetString("wg-plot-state", ("holds", psion.Holds),
            ("max", psion.UsableCapacity),
            ("quiet", WGPsionicWheelPopup.StrainWord(psion) ?? WGPsionicWheelPopup.QuietWord(psion, carried)), ("field", psion.Field.ToString("0.00")));
        Warn(carried ? "wg-field-carried" : psion.Interference == WGEsperInterferenceLevel.Off ? null : $"wg-field-jam-{WGEsperInterference.Key(psion.Interference)}");
        if (psion.Debt > 0)
            _state.Text += Loc.GetString("wg-plot-debt", ("debt", psion.Debt));
        _sense.Text = Loc.GetString(_look.Looking ? "wg-plot-on" : "wg-plot-off");
        _sense.Pressed = _look.Looking;
        // Shut eyes keep it on.
        _sense.Disabled = _eyes.Pressed = _system.EyesShut;
        _sweep.Disabled = !_look.Looking;
        // The closed-eye view turns the same ones, and may be open beside this.
        foreach (var (box, variable) in _preferences)
        {
            box.Pressed = _cfg.GetCVar(variable);
        }

        _plot.Refresh();
        foreach (var (button, key, band) in _filters)
        {
            if (_look.Band == band && !button.Pressed)
                button.Pressed = true;
            button.Text = Loc.GetString("wg-plot-filter", ("name", Loc.GetString(key)), ("count", _plot.Count(band)));
            if (button.Pressed)
                button.Label.FontColorOverride = Deck.Digital ? Deck.Accent : Deck.Ink;
            else if (band != WGFieldBand.All)
                button.Label.FontColorOverride = WGPsionicLookSystem.Tint(band == (WGFieldBand.Damage | WGFieldBand.Critical) ? WGFieldBand.Critical : band);
            else
                button.Label.FontColorOverride = Deck.Cream;
        }
        _contact.Text = _plot.NameText;
        _contact.FontColorOverride = _plot.Ink;
        _bearing.Text = _plot.BearingText;
        _reading.Text = _plot.CountText;
        _meter.Value = _look.Sample?.Interference ?? 0;
        if (_look.Sample is { } s)
        {
            _air.Text = Loc.GetString("wg-field-air", ("pressure", Value(s.Pressure)), ("heat", Value(s.AirCelsius)),
                ("noise", s.Airborne), ("total", s.Interference));
            _body.Text = Loc.GetString("wg-field-body", ("pain", Value(s.Pain)), ("rad", Value(s.Radiation)),
                ("radio", Loc.GetString(s.Radio ? "wg-field-pulse" : "wg-field-idle")));
            if (s.Sheltered)
                _contact.Text = Loc.GetString("wg-field-sheltered");
        }
        else
        {
            _air.Text = Loc.GetString(_look.Looking ? "wg-field-wait" : carried ? "wg-psionics-refuse-carried" : "wg-field-off");
            _body.Text = _reading.Text = string.Empty;
        }

        _rank.Text = Loc.GetString(psion.Astral ? "wg-field-rank-astral" : "wg-field-rank", ("rank", psion.Rank), ("experience", psion.Experience.ToString("0.#")));
        _disciplines.Text = Loc.GetString("wg-field-depth", ("first", Discipline(psion.Primary)), ("a", psion.PrimaryDepth),
            ("second", Discipline(psion.Secondary)), ("b", psion.SecondaryDepth));
        _growth.Text = Loc.GetString(psion.Rank >= WGPsionicRanks.Max ? "wg-field-max" :
            psion.TrialReady ? "wg-field-ready" : "wg-field-growing");

        if (!_powers.Visible)
            return;
        for (var i = 0; i < _slots.Length; i++)
            _slots[i].Text = _system.Binding(i) is { } key
                ? Loc.GetString("wg-field-slot", ("index", i + 1), ("key", key))
                : Loc.GetString("wg-field-slot-unbound", ("index", i + 1));
        var assigned = _system.Shortcut(_slot);
        _assignment.Text = Loc.GetString("wg-field-bound", ("index", _slot + 1),
            ("name", assigned.Length > 0 && psion.Powers.Contains(assigned) && _proto.TryIndex<WGPsionicPowerPrototype>(assigned, out var power)
                ? Loc.GetString(power.Name) : Loc.GetString("wg-field-none")));

        var changed = psion.Powers.Count != _known.Count || _listed != (psion.Interference, carried);
        for (var i = 0; !changed && i < _known.Count; i++)
            changed = psion.Powers[i].Id != _known[i];
        if (changed)
            Rebuild(psion, carried);
    }

    /// <summary>Says plainly, on every page, what keeps their powers from them: a suppression field, or somebody carrying them.</summary>
    private void Warn(string? line)
    {
        _state.FontColorOverride = line == null ? Deck.Cream : Deck.Red;
        if (_warned == line)
            return;

        _warned = line;
        _warning.Visible = line != null;
        if (line != null)
            _warningText.SetMessage(FormattedMessage.FromMarkupPermissive(Loc.GetString(line), out _));
    }

    private static string Value(int? n) => n?.ToString() ?? Loc.GetString("wg-field-none");

    private sealed class InterferenceMeter : Control
    {
        public int Value;

        public InterferenceMeter()
        {
            MinHeight = 8;
            HorizontalExpand = true;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            var cell = PixelSize.X / 40f;
            var end = Value * 0.4f;
            for (var i=0;i<40;i++)
            {
                var start = new Vector2(i*cell,0);
                var size = new Vector2(Math.Max(1,cell-2), PixelSize.Y);
                handle.DrawRect(UIBox2.FromDimensions(start,size), Deck.Skin.Edge);
                if (i >= end)
                    continue;
                size.X *= Math.Min(1,end-i);
                handle.DrawRect(UIBox2.FromDimensions(start,size),i>=30?Deck.Red:Deck.Accent);
            }
        }
    }

    private string Discipline(ProtoId<WGPsionicDisciplinePrototype>? id) =>
        id is { } key && _proto.TryIndex(key, out var discipline)
            ? Loc.GetString(discipline.Name) : Loc.GetString("wg-psionics-wheel-no-discipline");

    private void Rebuild(WGPsionComponent psion, bool carried)
    {
        _known.Clear();
        _listed = (psion.Interference, carried);
        _list.RemoveAllChildren();
        foreach (var id in psion.Powers)
        {
            _known.Add(id.Id);
            if (!_proto.TryIndex(id, out var p) || p.Page == WGPsionicPage.Undercurrent && psion.UndercurrentBarred)
                continue;

            var row = Row();
            var show = new CheckBox { Text = Loc.GetString("wg-field-wheel"), Pressed = _system.ShowOnWheel(p.ID), MinWidth = KeyWidth };
            show.OnToggled += _ => _system.ToggleWheelPower(p.ID);
            var use = new Button
            {
                Text = Loc.GetString(p.Name), ToolTip = Loc.GetString(p.Description), SetWidth = NameWidth, ClipText = true,
                Disabled = carried || !WGEsperInterference.Allows(psion.Interference, p),
            };
            use.AddStyleClass("WgWeapon"); // lines the names up on the left
            use.OnPressed += _ => _system.Use(p.ID);
            var assign = Click("wg-field-assign", () => _system.Assign(_slot, p.ID));
            assign.MinWidth = KeyWidth;
            row.AddChild(use);
            row.AddChild(new Label
            {
                Text = Loc.GetString("wg-field-cost", ("cost", p.Cost + WGEsperInterference.ExtraCost(psion.Interference, p))),
                MinWidth = CostWidth,
            });
            row.AddChild(new Control { HorizontalExpand = true });
            row.AddChild(assign);
            row.AddChild(show);
            Deck.Apply(row);
            _list.AddChild(row);
        }
    }
}
