using System.Linq;
using System.Numerics;
using Content.Client.Message;
using Content.Shared._WG.Psionics.Undercurrent;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Undercurrent;

/// <summary>
/// The psion's picker for one Undercurrent power: a colour and a pattern for Tint, words in a frame for Thought, one
/// of a list for Urge, Feeling and Touch, a length of time for Thread. The server checks whatever it sends.
/// </summary>
public sealed partial class WGUndercurrentPickWindow : DefaultWindow
{
    [Dependency] private IPrototypeManager _proto = default!;

    public event Action<WGUndercurrentPickMessage>? OnPick;

    private static readonly string[] Presets =
    {
        "#e8a23c", "#e05a6a", "#d67fd0", "#8f7fe6", "#6fb6ff", "#5fd1c9", "#7fd18a", "#e8e06a", "#f2f2f2",
    };

    private readonly BoxContainer _body;

    public WGUndercurrentPickWindow()
    {
        IoCManager.InjectDependencies(this);
        MinSize = new Vector2(380, 150);
        _body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(6),
        };
        Contents.AddChild(_body);
    }

    public void Set(WGUndercurrentPickState state)
    {
        var power = Loc.GetString($"wg-undercurrent-kind-{state.Kind.ToString().ToLowerInvariant()}");
        Title = Loc.GetString("wg-undercurrent-pick-title", ("power", power), ("name", state.Target));
        _body.RemoveAllChildren();
        switch (state.Kind)
        {
            case WGUndercurrentKind.Tint:
                BuildTint(state.Colour);
                break;
            case WGUndercurrentKind.Thread:
                BuildThread();
                break;
            case WGUndercurrentKind.Thought:
                BuildThought(state.Colour);
                break;
            default:
                BuildList(state.Kind);
                break;
        }
    }

    private List<WGUndercurrentOptionPrototype> Options(WGUndercurrentKind kind)
    {
        return _proto.EnumeratePrototypes<WGUndercurrentOptionPrototype>()
            .Where(option => option.Kind == kind)
            .OrderBy(option => option.Order)
            .ThenBy(option => option.ID)
            .ToList();
    }

    private void BuildList(WGUndercurrentKind kind)
    {
        foreach (var option in Options(kind))
        {
            var id = option.ID;
            var button = new Button
            {
                Text = Loc.GetString(option.Name),
                ToolTip = Loc.GetString(option.Line, ("psion", Loc.GetString("wg-undercurrent-pick-you"))),
            };
            button.OnPressed += _ => OnPick?.Invoke(new WGUndercurrentPickMessage { Option = id });
            _body.AddChild(button);
        }
    }

    private void BuildThought(Color colour)
    {
        var frames = Options(WGUndercurrentKind.Thought);
        var frame = new OptionButton();
        for (var i = 0; i < frames.Count; i++)
        {
            frame.AddItem(Loc.GetString(frames[i].Name), i);
        }

        var words = new LineEdit
        {
            PlaceHolder = Loc.GetString("wg-undercurrent-pick-words"),
            IsValid = text => text.Length <= WGUndercurrentLimits.MaxWords,
        };
        var preview = new RichTextLabel();
        var send = new Button { Text = Loc.GetString("wg-undercurrent-pick-send") };

        void Refresh()
        {
            if (frames.Count == 0)
                return;

            var typed = words.Text.Trim();
            var shown = typed.Length == 0 ? Loc.GetString("wg-undercurrent-pick-words") : typed;
            var line = Loc.GetString(frames[frame.SelectedId].Line, ("words", FormattedMessage.EscapeText(shown)), ("psion", string.Empty));
            preview.SetMarkup(Loc.GetString("wg-undercurrent-line", ("colour", colour.ToHexNoAlpha()), ("line", line)));
            send.Disabled = typed.Length == 0;
        }

        frame.OnItemSelected += args =>
        {
            frame.SelectId(args.Id);
            Refresh();
        };
        words.OnTextChanged += _ => Refresh();
        send.OnPressed += _ =>
        {
            if (frames.Count == 0)
                return;

            OnPick?.Invoke(new WGUndercurrentPickMessage { Option = frames[frame.SelectedId].ID, Words = words.Text });
            words.Clear();
            Refresh();
        };

        _body.AddChild(frame);
        _body.AddChild(words);
        _body.AddChild(preview);
        _body.AddChild(send);
        Refresh();
    }

    private void BuildTint(Color own)
    {
        var colour = own;
        var swatches = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        var hex = new LineEdit { Text = own.ToHexNoAlpha(), HorizontalExpand = true };
        var group = new ButtonGroup();

        void Swatch(Color value, bool pressed)
        {
            var button = new Button
            {
                MinSize = new Vector2(28, 24),
                ToggleMode = true,
                Group = group,
                Pressed = pressed,
                ModulateSelfOverride = value,
                ToolTip = value.ToHexNoAlpha(),
            };
            button.OnPressed += _ =>
            {
                colour = value;
                hex.Text = value.ToHexNoAlpha();
            };
            swatches.AddChild(button);
        }

        Swatch(own, true);
        foreach (var preset in Presets)
        {
            Swatch(Color.FromHex(preset), false);
        }

        hex.OnTextChanged += args =>
        {
            if (Color.TryFromHex(args.Text.Trim(), out var typed))
                colour = typed;
        };

        var pattern = new OptionButton();
        pattern.AddItem(Loc.GetString("wg-undercurrent-pick-pattern-steady"), (int) WGUndercurrentPattern.Steady);
        pattern.AddItem(Loc.GetString("wg-undercurrent-pick-pattern-breath"), (int) WGUndercurrentPattern.Breath);
        pattern.AddItem(Loc.GetString("wg-undercurrent-pick-pattern-heartbeat"), (int) WGUndercurrentPattern.Heartbeat);
        pattern.OnItemSelected += args => pattern.SelectId(args.Id);

        var clear = new CheckBox { Text = Loc.GetString("wg-undercurrent-pick-clear") };
        var (lasts, seconds) = Lasts(WGUndercurrentLimits.MinTint, WGUndercurrentLimits.MaxTint, 60f);

        var send = new Button { Text = Loc.GetString("wg-undercurrent-pick-send"), HorizontalExpand = true };
        send.OnPressed += _ => OnPick?.Invoke(new WGUndercurrentPickMessage
        {
            Colour = colour,
            Pattern = (WGUndercurrentPattern) pattern.SelectedId,
            Clear = clear.Pressed,
            Seconds = seconds.Value,
        });
        var stop = new Button { Text = Loc.GetString("wg-undercurrent-pick-stop-tint"), HorizontalExpand = true };
        stop.OnPressed += _ => OnPick?.Invoke(new WGUndercurrentPickMessage { Stop = true });

        _body.AddChild(swatches);
        _body.AddChild(Row(new Label { Text = Loc.GetString("wg-undercurrent-pick-colour") }, hex));
        _body.AddChild(Row(new Label { Text = Loc.GetString("wg-undercurrent-pick-pattern") }, pattern));
        _body.AddChild(clear);
        _body.AddChild(lasts);
        _body.AddChild(Row(send, stop));
    }

    private void BuildThread()
    {
        var (lasts, seconds) = Lasts(WGUndercurrentLimits.MinThread, WGUndercurrentLimits.MaxThread, 120f);
        var send = new Button { Text = Loc.GetString("wg-undercurrent-pick-send"), HorizontalExpand = true };
        send.OnPressed += _ => OnPick?.Invoke(new WGUndercurrentPickMessage { Seconds = seconds.Value });
        var stop = new Button { Text = Loc.GetString("wg-undercurrent-pick-stop-thread"), HorizontalExpand = true };
        stop.OnPressed += _ => OnPick?.Invoke(new WGUndercurrentPickMessage { Stop = true });

        _body.AddChild(new Label { Text = Loc.GetString("wg-undercurrent-pick-thread") });
        _body.AddChild(lasts);
        _body.AddChild(Row(send, stop));
    }

    /// <summary>A slider for how long something lasts, with its seconds written beside it.</summary>
    private static (Control Row, Slider Slider) Lasts(float min, float max, float start)
    {
        var slider = new Slider { MinValue = min, MaxValue = max, Value = start, HorizontalExpand = true };
        var label = new Label { MinSize = new Vector2(48, 0) };

        void Refresh()
        {
            label.Text = Loc.GetString("wg-undercurrent-pick-seconds", ("seconds", (int) slider.Value));
        }

        slider.OnValueChanged += _ => Refresh();
        Refresh();
        return (Row(new Label { Text = Loc.GetString("wg-undercurrent-pick-lasts") }, slider, label), slider);
    }

    private static BoxContainer Row(params Control[] controls)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        foreach (var control in controls)
        {
            row.AddChild(control);
        }

        return row;
    }
}
