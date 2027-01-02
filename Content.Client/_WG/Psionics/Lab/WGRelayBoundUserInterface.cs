using System.Numerics;
using Content.Shared._WG.Psionics.Lab;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Deck = Content.Client._WG.CombatConsole.WGInstrumentTheme;

namespace Content.Client._WG.Psionics.Lab;

/// <summary>Read-only observer terminal for field exercises.</summary>
[UsedImplicitly]
public sealed class WGRelayBoundUserInterface(EntityUid owner, Enum key) : BoundUserInterface(owner, key)
{
    private WGRelayTraceWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGRelayTraceWindow>();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WGRelayState reading)
            _window?.Display(reading);
    }
}

/// <summary>Paired instrument traces share a time base. No player identities or abilities are exposed.</summary>
public sealed class WGRelayTraceWindow : DefaultWindow
{
    private readonly WGRelayPlot _scope = new() { MinSize = new Vector2(320, 88), HorizontalExpand = true, VerticalExpand = true };
    private readonly Label _noise = new();
    private readonly Label _events = new() { HorizontalExpand = true, HorizontalAlignment = HAlignment.Right };
    private readonly Label _coils = new();
    private readonly Label _mats = new();
    private readonly Label _hunt = new();
    private readonly Label _reading = new() { ClipText = true, HorizontalExpand = true };

    public WGRelayTraceWindow()
    {
        Title = Loc.GetString("wg-relay-monitor-title");
        MinSize = new Vector2(524, 460);
        Deck.FitWindow(this, new Vector2(642, 506));
        Resizable = true;
        _noise.FontColorOverride = Deck.Green;
        _events.FontColorOverride = Deck.Accent;
        _reading.FontColorOverride = Deck.Cream;
        var chart = Deck.Column(Deck.Row(_noise, _events), _scope);
        chart.VerticalExpand = true;
        var root = Deck.Column(
            Deck.Panel("wg-relay-monitor-scope", chart, true, padding: 9, gap: 3),
            Deck.Panel("wg-relay-monitor-room", Deck.Column(_coils, _hunt), padding: 9, gap: 3),
            Deck.Panel("wg-relay-monitor-study", Deck.Column(_mats, _reading), padding: 9, gap: 3));
        root.Margin = new Thickness(7);
        Deck.Install(root);
        Contents.AddChild(root);
    }

    public void Display(WGRelayState state)
    {
        _scope.Sample = state;
        var count = 0;
        foreach (var burst in state.Casts)
            count += burst;
        _events.Text = Loc.GetString("wg-relay-monitor-count", ("n", count));
        _noise.Text = Loc.GetString("wg-relay-monitor-noise", ("n", (int) state.Noise[^1]));
        _coils.Text = Loc.GetString("wg-relay-monitor-coils", ("live", state.LiveCoils), ("total", state.TotalCoils));
        _mats.Text = Loc.GetString("wg-relay-monitor-mats", ("mats", state.Mats), ("active", state.Recording));
        _hunt.Text = Loc.GetString(state.Hunt ? "wg-relay-monitor-found" : "wg-relay-monitor-idle");
        _hunt.FontColorOverride = state.Hunt ? Deck.Accent : Deck.Muted;
        _reading.Text = state.Reading ?? Loc.GetString("wg-relay-monitor-none");
    }
}

/// <summary>Thirty seconds of actual noise and cast counts. A flat line means quiet.</summary>
public sealed class WGRelayPlot : Control
{
    public WGRelayState? Sample;

    protected override void Draw(DrawingHandleScreen h)
    {
        base.Draw(h);
        var width = PixelWidth;
        var height = PixelHeight;
        h.DrawRect(UIBox2.FromDimensions(Vector2.Zero, PixelSize), Color.FromHex("#1F192D"));
        var grid = Color.FromHex("#453951");
        for (var i = 1; i < 12; i++)
            h.DrawLine(new Vector2(width * i / 12f, 0), new Vector2(width * i / 12f, height), grid);
        for (var i = 1; i < 6; i++)
            h.DrawLine(new Vector2(0, height * i / 6f), new Vector2(width, height * i / 6f), grid);
        if (Sample is not { } s || s.Noise.Length < 2)
            return;
        var stride = (width - 10f) / (s.Noise.Length - 1);
        for (var i = 0; i < s.Noise.Length; i++)
        {
            var x = 5 + stride * i;
            if (i > 0)
                h.DrawLine(new Vector2(x - stride, height * (.62f - .56f * s.Noise[i - 1] / 100)),
                    new Vector2(x, height * (.62f - .56f * s.Noise[i] / 100)), Deck.Green);
            var bar = Math.Min(4, (int) s.Casts[i]) * .06f * height + 2;
            h.DrawRect(UIBox2.FromDimensions(x - 2, height - 5 - bar, 4, bar), s.Casts[i] > 0 ? Deck.Accent : grid);
        }
    }
}
