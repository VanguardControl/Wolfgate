using System.Linq;
using System.Numerics;
using Content.Client.Resources;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Wolfmed.Life;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Deck = Content.Client._WG.CombatConsole.WGInstrumentTheme;

namespace Content.Client._WG.Psionics.Lab;

/// <summary>
/// One bed's patient: Wolfmed's vital signs beside the bed's guess at their mind. Whatever the monitor can't tell is
/// written as missing, never as nought.
/// </summary>
public sealed class WGPatientMonitorWindow : DefaultWindow
{
    public event Action<bool>? OnCanopy;
    public event Action? OnLink;
    public event Action? OnGuide;

    private readonly WGPatientPlot _plot;
    private readonly Label _scan = new() { ClipText = true, HorizontalExpand = true, Align = Label.AlignMode.Center };
    private readonly Label _patient = new() { ClipText = true, HorizontalExpand = true };
    private readonly RichTextLabel _state = new() { HorizontalExpand = true };
    private readonly RichTextLabel _signs = new() { HorizontalExpand = true };
    private readonly RichTextLabel _first = new() { HorizontalExpand = true };
    private readonly Label _blood = new();
    private readonly Label _warmth = new();
    private readonly Label _bed = new() { ClipText = true, HorizontalExpand = true };
    private readonly Label _shell = new() { ClipText = true, HorizontalExpand = true };
    private readonly Button _canopy = Deck.Button("wg-patient-canopy-close");
    private readonly Button _link = Deck.Button("wg-patient-link");
    private readonly Button _guide = Deck.Button("wg-patient-guide");
    private bool _closed;

    public WGPatientMonitorWindow()
    {
        Title = Loc.GetString("wg-patient-title");
        MinSize = new Vector2(660, 430);
        Deck.FitWindow(this, new Vector2(760, 470));
        Resizable = true;

        var names = IoCManager.Resolve<IPrototypeManager>().EnumeratePrototypes<WGPsionicDisciplinePrototype>()
            .OrderBy(discipline => discipline.Order)
            .Select(discipline => Loc.GetString(discipline.Name))
            .ToArray();
        _plot = new WGPatientPlot(IoCManager.Resolve<IResourceCache>().GetFont(Deck.Skin.MenuFonts, 10), names)
        {
            HorizontalExpand = true,
            VerticalExpand = true,
        };

        var mind = Deck.Column(_plot, _scan);
        mind.VerticalExpand = true;
        var body = Deck.Column(_patient, _state, _signs, _first, _blood, _warmth);
        var bed = Deck.Column(_bed, _shell, Deck.Row(_canopy, _link), _guide);
        var side = Deck.Column(
            Deck.Panel("wg-patient-body", body, true, padding: 9, gap: 3),
            Deck.Panel("wg-patient-bed", bed, padding: 9, gap: 3));
        side.VerticalExpand = true;
        side.MinWidth = 330;
        var left = Deck.Panel("wg-patient-mind", mind, true, padding: 9, gap: 3);
        var root = Deck.Row(left, side);
        root.VerticalExpand = true;
        root.Margin = new Thickness(7);
        Deck.Install(root);
        Contents.AddChild(root);

        _canopy.OnPressed += _ => OnCanopy?.Invoke(!_closed);
        _link.OnPressed += _ => OnLink?.Invoke();
        _guide.ToolTip = Loc.GetString("wg-patient-guide-hint");
        _guide.OnPressed += _ => OnGuide?.Invoke();
    }

    public void Show(WGPatientMonitorState state)
    {
        _closed = state.Closed;
        _plot.Show(state);
        _scan.Text = Loc.GetString(Scan(state));
        _scan.FontColorOverride = state.Scan == WGPatientScan.Read ? Deck.Cream : Deck.Muted;

        _patient.Text = state.Patient ?? Loc.GetString(state.Linked ? "wg-patient-empty" : "wg-patient-unlinked");
        _patient.FontColorOverride = state.Patient == null ? Deck.Muted : Deck.Cream;
        var held = state.Patient != null;
        _state.Visible = _signs.Visible = _first.Visible = _blood.Visible = _warmth.Visible = held;
        if (held)
            Vitals(state);

        _bed.Text = state.Linked
            ? Loc.GetString("wg-patient-bed-at", ("steps", state.Steps), ("way", Loc.GetString($"wg-patient-way-{state.Way.ToString().ToLowerInvariant()}")))
            : Loc.GetString("wg-patient-unlinked");
        _bed.FontColorOverride = state.Linked ? Deck.Cream : Deck.Red;
        _shell.Visible = state.Linked;
        _shell.Text = Loc.GetString((state.Closed, state.Shielded) switch
        {
            (true, true) => "wg-patient-shell-sealed",
            (true, false) => "wg-patient-shell-dark",
            _ => "wg-patient-shell-open",
        });
        _shell.FontColorOverride = state.Closed && state.Shielded ? Deck.Green : Deck.Muted;
        _canopy.Disabled = !state.Linked;
        _guide.Disabled = !state.Closed || state.Patient == null;
        _canopy.Text = Loc.GetString(state.Closed ? "wg-patient-canopy-open" : "wg-patient-canopy-close");
    }

    private void Vitals(WGPatientMonitorState state)
    {
        var report = state.Vitals;
        Write(_state, report == null ? Loc.GetString("wg-patient-no-signs") : WolfmedVitalsText.StateLine(report),
            report == null ? Deck.Muted : report.State == WolfmedVitalsState.Up ? Deck.Green : Deck.Red);

        _signs.Visible = report != null;
        if (report != null)
            Write(_signs, WolfmedVitalsText.VitalsLine(report), Deck.Cream);

        var first = report == null ? null : WolfmedVitalsText.DoFirstLine(report);
        _first.Visible = first != null;
        if (first != null)
            Write(_first, first, Deck.Accent);

        var missing = Loc.GetString("wg-patient-missing");
        _blood.Text = Loc.GetString(report is { Mechanical: true } ? "wg-patient-fluid" : "wg-patient-blood",
            ("value", report is { Blood: >= 0f }
                ? Loc.GetString("wg-patient-percent", ("n", WolfmedVitalsText.Whole(report.Blood * 100f)))
                : missing));
        _warmth.Text = Loc.GetString("wg-patient-warmth",
            ("value", state.Temperature is { } kelvin
                ? Loc.GetString("wg-patient-degrees", ("n", WolfmedVitalsText.Number(kelvin - 273.15f)))
                : missing));
        _blood.FontColorOverride = report is { Blood: >= 0f } ? Deck.Cream : Deck.Muted;
        _warmth.FontColorOverride = state.Temperature != null ? Deck.Cream : Deck.Muted;
    }

    private static void Write(RichTextLabel label, string text, Color colour)
    {
        var message = new FormattedMessage();
        message.PushColor(colour);
        message.AddText(text);
        message.Pop();
        label.SetMessage(message);
    }

    /// <summary>The line under the picture. A flat reading gets the same words whoever is in the bed.</summary>
    private static string Scan(WGPatientMonitorState state)
    {
        return state.Scan switch
        {
            WGPatientScan.Settling => "wg-patient-scan-settling",
            WGPatientScan.Read when state.Reading is { } reading && reading.All(value => value <= WGPatientReading.Flat) => "wg-patient-scan-flat",
            WGPatientScan.Read => "wg-patient-scan-read",
            _ when state.Patient == null => "wg-patient-scan-empty",
            _ => "wg-patient-scan-none",
        };
    }
}
