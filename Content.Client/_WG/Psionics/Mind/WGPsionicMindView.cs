using System.Numerics;
using Content.Client._WG.Psionics.Wheel;
using Content.Client.Resources;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.Shared._WG.Psionics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Mind;

/// <summary>
/// The words over the closed-eye view, and the pointer in it. It lies over the game's view and leaves the chat alone. The
/// picture itself is <see cref="WGPsionicMindOverlay"/>.
/// </summary>
public sealed partial class WGPsionicMindView : LayoutContainer
{
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const string Italic = "/Fonts/NotoSansDisplay/NotoSansDisplay-Italic.ttf";
    private const string Regular = "/Fonts/NotoSansDisplay/NotoSansDisplay-Regular.ttf";

    private static readonly Color Bright = Color.FromHex("#f3f0ff");
    private static readonly Color Dim = Color.FromHex("#a9adc4");

    /// <summary>One turn of the mouse wheel moves one place, however fast it is spun.</summary>
    private static readonly TimeSpan WheelRest = TimeSpan.FromSeconds(0.45);

    private readonly WGPsionicMindSystem _system;
    private readonly InGameScreen _screen;
    private readonly BoxContainer _column;
    private readonly WGMindWord _up;
    private readonly WGMindWord _down;
    private readonly Label _impression;
    private readonly Label _plain;
    private readonly Label _plainMore;
    private readonly BoxContainer _say;
    private readonly BoxContainer _tools;
    private readonly BoxContainer _habits;
    private readonly Control _lift;
    private readonly Font _wordFont;
    private string _toolKey = string.Empty;
    private string _said = string.Empty;
    private float _shown;
    private float _spoken;
    private TimeSpan _wheeled;

    /// <summary>Whether the pointer is on the picture, and not on a word or the chat.</summary>
    public bool Pointed => UserInterfaceManager.CurrentlyHovered == this;

    public WGPsionicMindView(WGPsionicMindSystem system, InGameScreen screen)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _screen = screen;
        MouseFilter = MouseFilterMode.Stop;
        _wordFont = _cache.GetFont(Italic, 13);

        _up = Word(string.Empty, system.Up);
        _down = Word(string.Empty, system.Down);
        _impression = Line(_cache.GetFont(Italic, 20), Bright);
        _plain = Line(_cache.GetFont(Regular, 11), Dim);
        _plainMore = Line(_cache.GetFont(Regular, 11), Dim);
        _say = Stack(BoxContainer.LayoutOrientation.Vertical, 2);
        _say.AddChild(_impression);
        _say.AddChild(_plain);
        _say.AddChild(_plainMore);
        _tools = Stack(BoxContainer.LayoutOrientation.Horizontal, 16);
        _tools.MinHeight = 31;
        _lift = new Control { MinHeight = 96, MouseFilter = MouseFilterMode.Ignore };
        _habits = Stack(BoxContainer.LayoutOrientation.Vertical, 0);
        _column = Stack(BoxContainer.LayoutOrientation.Vertical, 5);
        _column.HorizontalAlignment = HAlignment.Stretch;
        _column.AddChild(_up);
        _column.AddChild(new Control { VerticalExpand = true, MouseFilter = MouseFilterMode.Ignore });
        _column.AddChild(_say);
        _column.AddChild(_tools);
        _column.AddChild(_habits);
        _column.AddChild(_down);
        _column.AddChild(_lift);
        AddChild(_column);
        SetAnchorAndMarginPreset(_column, LayoutPreset.Wide, margin: 10);
    }

    private static BoxContainer Stack(BoxContainer.LayoutOrientation orientation, int gap) => new()
    {
        Orientation = orientation,
        SeparationOverride = gap,
        HorizontalAlignment = HAlignment.Center,
        MouseFilter = MouseFilterMode.Ignore,
    };

    private static Label Line(Font font, Color colour) => new()
    {
        FontOverride = font,
        FontColorOverride = colour,
        FontColorShadowOverride = Color.Black.WithAlpha(0.8f),
        ShadowOffsetXOverride = 1,
        ShadowOffsetYOverride = 1,
        HorizontalAlignment = HAlignment.Center,
        // An empty line keeps its height, so the words don't jump about.
        Text = " ",
    };

    private WGMindWord Word(string text, Action press, bool on = false, string? hint = null)
    {
        var word = new WGMindWord(_wordFont) { Text = text, On = on, Own = _system.Tint, ToolTip = hint, HorizontalAlignment = HAlignment.Center };
        word.OnPressed += _ => press();
        return word;
    }

    protected override bool HasPoint(Vector2 point)
    {
        return _system.State.Shut && base.HasPoint(point) && !_screen.ChatBox.GlobalRect.Contains(point + GlobalPosition);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function == EngineKeyFunctions.UIClick)
        {
            _system.Press();
            args.Handle();
        }
        else if (args.Function == EngineKeyFunctions.UIRightClick)
        {
            _system.Up();
            args.Handle();
        }
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        args.Handle();
        if (_timing.RealTime - _wheeled < WheelRest || args.Delta.Y == 0f)
            return;

        _wheeled = _timing.RealTime;
        if (args.Delta.Y < 0f)
            _system.Down();
        else
            _system.Up();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_screen.GetWidget<MainViewport>() is not { } viewport)
            return;

        SetPosition(this, viewport.GlobalPosition - _screen.GlobalPosition);
        SetSize = viewport.Size;

        var state = _system.State;
        var place = state.Place;
        var shut = state.Shut;
        _up.Visible = shut;
        // With open eyes the words have the hands and pockets under them.
        _lift.Visible = !shut;
        _up.Text = Loc.GetString($"wg-mind-up-{(int) place}");
        _up.Own = _down.Own = _system.Tint;
        // Both keep their room when they are empty, so the words above them stay where they are.
        var further = place is WGMindPlace.Room or WGMindPlace.Self;
        _down.Visible = shut && place != WGMindPlace.Habits;
        _down.Text = further ? Loc.GetString(place == WGMindPlace.Room ? "wg-mind-down-1" : "wg-mind-down-2") : " ";
        _down.MouseFilter = further ? MouseFilterMode.Stop : MouseFilterMode.Ignore;
        _tools.Visible = shut && place != WGMindPlace.Habits;
        _habits.Visible = shut && place == WGMindPlace.Habits;

        var showing = !shut ? 1f : Math.Clamp((state.Inside - 0.45f) / 0.6f, 0f, 1f);
        _shown = state.Calm ? 1f : showing;
        _up.Fade = _down.Fade = _shown;
        Speak(args.DeltaSeconds);
        Tools(shut);
        var box = _say.GlobalPixelRect;
        if (_tools is { Visible: true, ChildCount: > 0 })
            box = Both(box, _tools.GlobalPixelRect);
        if (further)
            box = Both(box, _down.GlobalPixelRect);
        _system.Written(shut ? box : default, shut && _screen.ChatBox.VisibleInTree ? _screen.ChatBox.GlobalPixelRect : default);
    }

    private static UIBox2i Both(UIBox2i a, UIBox2i b)
    {
        return new UIBox2i(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
    }

    /// <summary>New words fade in; a long plain line is broken in two.</summary>
    private void Speak(float seconds)
    {
        var words = _system.Impression + "\n" + _system.PlainWords;
        if (words != _said)
        {
            var same = _said.Split('\n')[0] == _system.Impression;
            _said = words;
            if (!same)
                _spoken = 0f;
            _impression.Text = _system.Impression.Length == 0 ? " " : _system.Impression;
            var (first, second) = Break(_system.PlainWords, Math.Max(280f, Size.X - 60f));
            _plain.Text = first.Length == 0 ? " " : first;
            _plainMore.Text = second.Length == 0 ? " " : second;
        }

        _spoken = _system.State.Calm ? 1f : Math.Min(1f, _spoken + seconds * 5f);
        var fade = _spoken * _shown;
        _impression.FontColorOverride = Bright.WithAlpha(fade);
        _plain.FontColorOverride = _plainMore.FontColorOverride = Dim.WithAlpha(fade);
        var shadow = Color.Black.WithAlpha(0.8f * fade);
        _impression.FontColorShadowOverride = _plain.FontColorShadowOverride = _plainMore.FontColorShadowOverride = shadow;
    }

    /// <summary>Splits a line at the space nearest its middle, if it is too wide for one.</summary>
    private (string First, string Second) Break(string text, float room)
    {
        var font = _plain.FontOverride!;
        var wide = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            wide += font.GetCharMetrics(rune, 1f)?.Advance ?? 0;
        }

        if (wide <= Math.Min(room, 640f))
            return (text, string.Empty);

        var best = -1;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == ' ' && (best < 0 || Math.Abs(i - text.Length / 2) < Math.Abs(best - text.Length / 2)))
                best = i;
        }

        return best < 0 ? (text, string.Empty) : (text[..best], text[(best + 1)..]);
    }

    /// <summary>The words that do something here. They are made again only when what they say has changed.</summary>
    private void Tools(bool shut)
    {
        var place = _system.State.Place;
        var glyph = _system.Find(_system.Selected);
        var key = !shut ? string.Empty : $"{place}/{_system.Listen}/{_system.Selected}/{glyph?.Reflex}/{glyph?.Usable}/{glyph?.Lit}/{_system.Tint.ToHex()}"
            + (place == WGMindPlace.Habits ? $"{_system.Habit(WGPsionicsCVars.QuickItems)}{_system.Habit(WGPsionicsCVars.ContextWheel)}{_system.Habit(WGPsionicsCVars.FloatingHands)}{_system.Habit(WGPsionicsCVars.TellVisual)}{_system.Habit(WGPsionicsCVars.BleedVisual)}{_system.Habit(WGPsionicsCVars.RingingEars)}{_system.WindowOpen}" : string.Empty)
            + (glyph?.Power is { } shown ? _system.OnWheel(shown.ID).ToString() : string.Empty);
        foreach (var child in _tools.Children)
        {
            if (child is WGMindWord word)
                word.Fade = _shown;
        }

        if (key == _toolKey)
            return;

        _toolKey = key;
        _tools.RemoveAllChildren();
        _habits.RemoveAllChildren();
        if (!shut)
            return;

        switch (place)
        {
            case WGMindPlace.Room:
                foreach (var listen in Enum.GetValues<WGMindListen>())
                {
                    _tools.AddChild(Word(Loc.GetString($"wg-mind-listen-{listen.ToString().ToLowerInvariant()}"), () => _system.Attend(listen), _system.Listen == listen));
                }

                break;
            case WGMindPlace.Self or WGMindPlace.Under when glyph?.Power is { } power:
                if (glyph.Usable)
                    _tools.AddChild(Word(Loc.GetString(Verb(power.ID, glyph.Lit)), _system.Reach));
                for (var i = 0; i < 4; i++)
                {
                    var slot = i;
                    _tools.AddChild(Word(Loc.GetString("wg-mind-reflex", ("index", slot + 1)), () => _system.Assign(slot, power.ID), glyph.Reflex == slot + 1));
                }

                _tools.AddChild(Word(Loc.GetString("wg-mind-on-wheel"), () => _system.ToggleWheel(power.ID), _system.OnWheel(power.ID), Loc.GetString("wg-mind-on-wheel-hint")));
                break;
            case WGMindPlace.Habits:
                Habit("wg-mind-habit-quick", WGPsionicsCVars.QuickItems);
                Habit("wg-mind-habit-context", WGPsionicsCVars.ContextWheel);
                Habit("wg-mind-habit-hands", WGPsionicsCVars.FloatingHands);
                Habit("wg-mind-habit-tell", WGPsionicsCVars.TellVisual);
                Habit("wg-mind-habit-bleed", WGPsionicsCVars.BleedVisual);
                Habit("wg-mind-habit-ringing", WGPsionicsCVars.RingingEars);
                _habits.AddChild(Word(Loc.GetString("wg-mind-habit-window"), _system.ToggleWindow, _system.WindowOpen));
                break;
        }
    }

    private void Habit(string text, Robust.Shared.Configuration.CVarDef<bool> habit)
    {
        _habits.AddChild(Word(Loc.GetString(text), () => _system.Turn(habit), _system.Habit(habit)));
    }

    private static string Verb(string power, bool lit) => power switch
    {
        WGPsionics.BeStill => lit ? "wg-mind-do-stir" : "wg-mind-do-still",
        WGPsionics.Overdraw => lit ? "wg-mind-do-less" : "wg-mind-do-more",
        WGPsionicMindSystem.Look => "wg-mind-do-look",
        _ => lit ? "wg-mind-do-release" : "wg-mind-do-reach",
    };
}

/// <summary>A word that can be pressed. It is underlined in the Esper's colour while it holds.</summary>
public sealed class WGMindWord : BaseButton
{
    private static readonly Color Quiet = Color.FromHex("#a9adc4");
    private static readonly Color Lit = Color.FromHex("#f3f0ff");

    private readonly Label _label;

    public bool On;
    public Color Own = Color.White;
    public float Fade = 1f;

    public string? Text
    {
        get => _label.Text;
        set
        {
            if (_label.Text != value)
                _label.Text = value;
        }
    }

    public WGMindWord(Font font)
    {
        MouseFilter = MouseFilterMode.Stop;
        _label = new Label { FontOverride = font, Margin = new Thickness(6, 3), ShadowOffsetXOverride = 1, ShadowOffsetYOverride = 1 };
        AddChild(_label);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _label.FontColorOverride = (IsHovered || On ? Lit : Quiet).WithAlpha(Fade);
        _label.FontColorShadowOverride = Color.Black.WithAlpha(0.8f * Fade);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (!On && !IsHovered)
            return;

        var y = PixelHeight - 3f * UIScale;
        var line = UIBox2.FromDimensions(new Vector2(6f * UIScale, y), new Vector2(PixelWidth - 12f * UIScale, MathF.Max(1f, MathF.Round(UIScale))));
        handle.DrawRect(line, On ? Own.WithAlpha(Fade) : Quiet.WithAlpha(0.5f * Fade));
    }
}
