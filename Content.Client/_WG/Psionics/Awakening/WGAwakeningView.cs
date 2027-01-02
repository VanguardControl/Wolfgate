using System.Linq;
using System.Numerics;
using Content.Client.Resources;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Awakening;

/// <summary>
/// The words of the awakening, laid over its picture, and the pointer in it. Every word is looked up in
/// <c>awakening.ftl</c> again a few times a second, so a change to that file shows without starting over. It leaves the
/// chat alone while anybody is speaking.
/// </summary>
public sealed partial class WGAwakeningView : LayoutContainer
{
    [Dependency] private IResourceCache _cache = default!;

    private const string Italic = "/Fonts/NotoSansDisplay/NotoSansDisplay-Italic.ttf";
    private const string Regular = "/Fonts/NotoSansDisplay/NotoSansDisplay-Regular.ttf";
    private const float ReadSeconds = 0.25f;

    private static readonly Color Bright = Color.FromHex("#e9edf8");
    private static readonly Color Soft = Color.FromHex("#c9d0e2");
    private static readonly Color Dim = Color.FromHex("#b4bcd1");

    private readonly WGAwakeningSystem _system;
    private readonly InGameScreen _screen;
    private readonly WGAwakeningScene _scene;
    private readonly WGSceneText _title;
    private readonly WGSceneText _plain;
    private readonly WGSceneText _note;
    private readonly WGSceneText _heading;
    private readonly WGSceneText _about;
    private readonly WGSceneWord _go;
    private readonly WGSceneWord _wake;
    private readonly WGSceneWord _back;
    private readonly WGSceneText[] _names;
    private readonly WGSceneText[] _tags;
    private readonly List<WGSceneWord> _answers = new();
    private readonly List<WGSceneText> _stars = new();
    private readonly List<WGSceneWord> _acts = new();
    private Font _large = default!;
    private Font _middle = default!;
    private Font _small = default!;
    private Font _tiny = default!;
    private Vector2 _pointer;
    private Vector2 _origin;
    private float _scale = 1f;
    private float _size = -1f;
    private float _read;
    private object? _key;

    public WGAwakeningView(WGAwakeningSystem system, WGAwakeningScene scene, InGameScreen screen)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _scene = scene;
        _screen = screen;
        MouseFilter = MouseFilterMode.Stop;
        CanKeyboardFocus = true;
        KeyboardFocusOnClick = true;
        Fonts(1f);

        _names = WGAwakeningSky.Order.Select(_ => Text(_middle, Soft)).ToArray();
        _tags = WGAwakeningSky.Order.Select(_ => Text(_tiny, Soft)).ToArray();
        _title = Text(_large, Bright);
        _plain = Text(_small, Dim);
        _note = Text(_small, Soft);
        _heading = Text(_middle, Bright);
        _about = Text(_small, Dim);
        _go = Word(_middle, scene.Go, true);
        _wake = Word(_small, () => scene.Wake(false), false);
        _back = Word(_small, () => scene.LookAt(-1), false);
    }

    /// <summary>The words grow with the picture, so that both keep the same proportions on any screen.</summary>
    private void Fonts(float size)
    {
        _size = size;
        _large = _cache.GetFont(Italic, (int) MathF.Round(19f * size));
        _middle = _cache.GetFont(Italic, (int) MathF.Round(14f * size));
        _small = _cache.GetFont(Regular, (int) MathF.Round(11f * size));
        _tiny = _cache.GetFont(Italic, (int) MathF.Round(10f * size));
    }

    private WGSceneText Text(Font font, Color colour)
    {
        var text = new WGSceneText(font) { Colour = colour, Visible = false };
        AddChild(text);
        return text;
    }

    private WGSceneWord Word(Font font, Action press, bool main)
    {
        var word = new WGSceneWord(font) { Main = main, Visible = false };
        word.OnPressed += _ => press();
        AddChild(word);
        return word;
    }

    // The pointer and the keys.

    protected override bool HasPoint(Vector2 point)
    {
        return _scene.Inside && base.HasPoint(point) && !(_system.Listening && _screen.ChatBox.GlobalRect.Contains(point + GlobalPosition));
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function == EngineKeyFunctions.UIClick)
        {
            Point(true);
            _scene.Press();
        }
        else if (args.Function == EngineKeyFunctions.UIRightClick)
            _scene.LookAt(-1);
        else if (args.Function == EngineKeyFunctions.TextCursorLeft)
            _scene.Nudge(-1, 0);
        else if (args.Function == EngineKeyFunctions.TextCursorRight)
            _scene.Nudge(1, 0);
        else if (args.Function == EngineKeyFunctions.TextCursorUp)
            _scene.Nudge(0, -1);
        else if (args.Function == EngineKeyFunctions.TextCursorDown)
            _scene.Nudge(0, 1);
        else if (args.Function == EngineKeyFunctions.TextSubmit)
            _scene.Enter();
        // Escape, for whatever has the keyboard. The first click gives it to this.
        else if (args.Function == EngineKeyFunctions.TextReleaseFocus)
            _scene.Escape();
        else
            return;

        args.Handle();
    }

    /// <summary>Only a pointer that moves or clicks says anything, so that the arrow keys can be used beside it.</summary>
    private void Point(bool clicked = false)
    {
        var at = UserInterfaceManager.MousePositionScaled.Position;
        if (!clicked && (at - _pointer).LengthSquared() < 1f)
            return;

        _pointer = at;
        var over = UserInterfaceManager.CurrentlyHovered;
        while (over != null && over != this)
        {
            over = over.Parent;
        }

        _scene.Point(over == null ? null : (at - GlobalPosition - _origin) / _scale);
        if (_answers.FindIndex(answer => answer is { Visible: true, IsHovered: true }) is var hovered and >= 0)
            _scene.HoverAnswer(hovered);
        _scene.HoverAct(_acts.FindIndex(act => act is { Visible: true, IsHovered: true }));
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_screen.GetWidget<MainViewport>() is not { } viewport)
            return;

        SetPosition(this, viewport.GlobalPosition - _screen.GlobalPosition);
        SetSize = viewport.Size;
        (_origin, _scale) = _system.Place(this);
        // Nothing can be put anywhere before there is a size to put it in.
        if (_scale < 0.1f)
            return;

        var size = Math.Clamp(_scale / 2f, 0.8f, 2f);
        if (Math.Abs(size - _size) > 0.06f)
        {
            Fonts(size);
            _names.Concat(new[] { _heading }).ToList().ForEach(text => text.Font = _middle);
            _tags.ToList().ForEach(text => text.Font = _tiny);
            _title.Font = _large;
            _plain.Font = _note.Font = _about.Font = _small;
            _go.Words.Font = _middle;
            _wake.Words.Font = _back.Words.Font = _small;
            _key = null;
        }

        Point();
        var key = (_scene.Stage, _scene.Question, _scene.Near, _scene.Open, _scene.Star, _scene.Acts.Count, _scene.SaidAt, _scene.Given);
        _read -= args.DeltaSeconds;
        if (!key.Equals(_key) || _read <= 0f)
        {
            _key = key;
            _read = ReadSeconds;
            Read();
        }

        Arrange();
    }

    // What the words are.

    private void Read()
    {
        // Pointed at, a path says its own line.
        Write(_title, _scene.Near >= 0 ? new WGAwakeningLine(WGAwakeningSky.Key(_scene.Near)) : _scene.Title);
        Write(_plain, _scene.Plain);
        Write(_note, _scene.Note);
        _title.Font = _scene.Stage == WGAwakeningStage.Sky ? _middle : _large;

        var sky = _scene.Stage == WGAwakeningStage.Sky;
        for (var i = 0; i < _names.Length; i++)
        {
            _names[i].Text = sky && _scene.Shows(i) ? _system.Path(i) : string.Empty;
            _tags[i].Text = !sky || !_scene.Shows(i) ? string.Empty
                : _scene.Yours(i) ? Loc.GetString("wg-awakening-yours")
                : i == _scene.Leaning && (_scene.Open < 0 || _scene.Open == i) ? Loc.GetString("wg-awakening-leaning")
                : string.Empty;
        }

        var open = sky ? _scene.Open : -1;
        var stars = open < 0 ? Array.Empty<WGAwakeningStar>() : WGAwakeningSky.Stars[open];
        while (_stars.Count < stars.Length)
        {
            _stars.Add(Text(_tiny, Soft));
        }

        for (var i = 0; i < _stars.Count; i++)
        {
            _stars[i].Font = _tiny;
            _stars[i].Text = i < stars.Length ? _system.Name(open, i) : string.Empty;
        }

        if (open >= 0 && _scene.Star >= 0)
        {
            var power = _system.Power(open, _scene.Star);
            _heading.Text = Loc.GetString($"wg-awakening-star-{power}");
            _about.Text = Loc.GetString("wg-awakening-star-plain", ("power", _system.Name(open, _scene.Star)), ("depth", stars[_scene.Star].Depth),
                ("plain", Loc.GetString($"wg-awakening-star-{power}-plain")));
        }
        else
        {
            _heading.Text = open < 0 ? string.Empty : Loc.GetString(WGAwakeningSky.Key(open));
            _about.Text = open < 0 ? string.Empty : Loc.GetString($"{WGAwakeningSky.Key(open)}-about");
        }

        _go.Words.Text = _scene.Can(open)
            ? Loc.GetString(_scene.Given.Step == Content.Shared._WG.Psionics.Progression.WGPsionicPathStep.Own ? "wg-awakening-own-choose" : "wg-awakening-choose")
            : string.Empty;
        _wake.Words.Text = _scene.Stage is WGAwakeningStage.Ask or WGAwakeningStage.Sky ? Loc.GetString("wg-awakening-open") : string.Empty;
        _back.Words.Text = !_scene.CanClose ? string.Empty
            : Loc.GetString(_scene.Given.Step == Content.Shared._WG.Psionics.Progression.WGPsionicPathStep.Own ? "wg-awakening-own-back" : "wg-awakening-back");

        var question = _scene.Asking;
        Match(_answers, question?.Answers.Count ?? 0, i => _scene.Answer(i));
        for (var i = 0; i < _answers.Count; i++)
        {
            _answers[i].Words.Font = _middle;
            _answers[i].Words.Text = question != null && i < question.Answers.Count ? Loc.GetString(question.Answers[i].Text) : string.Empty;
        }

        Match(_acts, _scene.Acts.Count, i =>
        {
            if (i < _scene.Acts.Count)
                _scene.Acts[i].Press();
        });
        for (var i = 0; i < _acts.Count; i++)
        {
            _acts[i].Words.Font = _middle;
            _acts[i].Words.Text = i < _scene.Acts.Count ? _system.Line(_scene.Acts[i].Text) : string.Empty;
            _acts[i].Main = i < _scene.Acts.Count && _scene.Acts[i].Main;
        }
    }

    private void Match(List<WGSceneWord> words, int count, Action<int> press)
    {
        while (words.Count < count)
        {
            var i = words.Count;
            words.Add(Word(_middle, () => press(i), false));
        }
    }

    private void Write(WGSceneText text, WGAwakeningLine? line)
    {
        text.Text = line == null ? string.Empty : _system.Line(line);
    }

    // Where they are. Everything is worked out in the picture's own pixels and scaled up from there.

    private void Arrange()
    {
        var stage = _scene.Stage;
        var size = _scene.Size;
        var fade = _scene.Calm ? 1f : Math.Clamp((_scene.Time - _scene.SaidAt) / 0.5f, 0f, 1f);
        // The words go with the lids, except those said over the room.
        var lids = _scene.Inside ? Math.Clamp(_scene.Eyes * 2f - 0.6f, 0f, 1f) : stage == WGAwakeningStage.End ? 1f : Math.Clamp(_scene.Eyes * 3f - 2f, 0f, 1f);
        var said = fade * lids;
        var mid = size.X / 2f;
        var room = size.X * _scale;

        var top = stage switch
        {
            WGAwakeningStage.Sky => 4f,
            WGAwakeningStage.Sure or WGAwakeningStage.Release => 8f,
            WGAwakeningStage.Room or WGAwakeningStage.End => size.Y * 0.62f,
            _ => size.Y * 0.13f,
        };
        _title.LineWidth = _plain.LineWidth = Math.Min(room * 0.9f, 780f * _size);
        var y = Centre(_title, mid, top, said);
        Centre(_plain, mid, y + 2f, said);

        var act = stage switch
        {
            WGAwakeningStage.Room => size.Y / 2f + 24f,
            WGAwakeningStage.Sure or WGAwakeningStage.Release => size.Y - 56f,
            _ => size.Y * 0.94f,
        };
        Acts(mid, act, said, stage == WGAwakeningStage.Room);
        Answers(lids * fade, room);
        Sky(lids);
    }

    /// <summary>The words that go on, side by side, with the note under them. They stand on a line, or hang from it.</summary>
    private void Acts(float middle, float line, float alpha, bool hang)
    {
        _note.LineWidth = Math.Min(_scene.Size.X * _scale * 0.9f, 640f * _size);
        var wide = 0f;
        var tall = 0f;
        foreach (var act in _acts)
        {
            Prepare(act, act.Words.Text.Length > 0, alpha);
            if (!act.Visible)
                continue;

            wide += act.DesiredSize.X;
            tall = Math.Max(tall, act.DesiredSize.Y);
        }

        _note.Visible = _note.Text.Length > 0;
        _note.Alpha = alpha;
        _note.Measure(Vector2Helpers.Infinity);
        var top = hang ? line : line - (tall + (_note.Visible ? _note.DesiredSize.Y + 2f : 0f)) / _scale;
        var x = _origin.X + middle * _scale - wide / 2f;
        for (var i = 0; i < _acts.Count; i++)
        {
            if (!_acts[i].Visible)
                continue;

            _acts[i].Marked = _scene.HotAct == i;
            SetPosition(_acts[i], new Vector2(x, _origin.Y + top * _scale));
            x += _acts[i].DesiredSize.X;
        }

        SetPosition(_note, new Vector2(_origin.X + middle * _scale - _note.DesiredSize.X / 2f, _origin.Y + top * _scale + tall + 2f));
    }

    private void Answers(float alpha, float room)
    {
        for (var i = 0; i < _answers.Count; i++)
        {
            var word = _answers[i];
            Prepare(word, word.Words.Text.Length > 0, alpha);
            if (!word.Visible)
                continue;

            var at = _scene.AnswerAt(i);
            var left = i % 2 == 0;
            word.Marked = _scene.HotAnswer == i;
            word.Words.Side = left ? 1f : 0f;
            word.Words.LineWidth = Math.Min(300f * _size, (left ? at.X : _scene.Size.X - at.X) * _scale - 44f);
            var x = _origin.X + (at.X + (left ? -6f : 6f)) * _scale - (left ? word.DesiredSize.X : 0f);
            SetPosition(word, new Vector2(x, _origin.Y + at.Y * _scale - word.DesiredSize.Y / 2f));
        }
    }

    private void Sky(float lids)
    {
        var sky = _scene.Stage == WGAwakeningStage.Sky;
        for (var i = 0; i < _names.Length; i++)
        {
            var cell = _scene.Cells[i];
            var open = _scene.Open == i;
            var alpha = lids * Math.Clamp(cell.Shown * 1.2f, 0f, 1f) * Math.Clamp(cell.Born * 3f, 0f, 1f);
            var x = _scene.Frame(i).Middle.X;
            // A name with nothing under it stands a little lower, so that every row reads as one.
            var line = MathHelper.Lerp(cell.Top + (_tags[i].Text.Length > 0 ? 1f : 5f), 25f, cell.Hot);
            _names[i].Colour = open || _scene.Near == i ? Color.White : Soft;
            _tags[i].Colour = _system.Tint;
            var under = Centre(_names[i], x, line, sky ? alpha : 0f);
            Centre(_tags[i], x, under - 2f, sky ? alpha : 0f);
        }

        Prepare(_wake, _wake.Words.Text.Length > 0, lids * 0.8f);
        SetPosition(_wake, new Vector2(_origin.X + 6f * _scale, _origin.Y + (_scene.Size.Y - 8f) * _scale - _wake.DesiredSize.Y));

        Prepare(_back, _back.Words.Text.Length > 0, lids * 0.8f);
        SetPosition(_back, new Vector2(_origin.X + (_scene.Side + 6f) * _scale, _origin.Y + 20f * _scale));

        var at = sky ? _scene.Open : -1;
        var shown = at < 0 ? 0f : lids * Math.Clamp(_scene.Cells[at].Hot * 2f - 0.9f, 0f, 1f);
        for (var i = 0; i < _stars.Count; i++)
        {
            _stars[i].Visible = _stars[i].Text.Length > 0;
            if (at < 0 || i >= WGAwakeningSky.Stars[at].Length)
                continue;

            var star = _scene.StarPlace(at, i);
            _stars[i].Colour = _scene.Star == i ? Color.White : Dim;
            Centre(_stars[i], star.X, star.Y + 16f, shown);
        }

        Prepare(_go, _go.Words.Text.Length > 0, shown);
        if (at < 0)
        {
            Centre(_heading, 0f, 0f, 0f);
            Centre(_about, 0f, 0f, 0f);
            _scene.Crowded = false;
            return;
        }

        var (middle, half) = _scene.Frame(at);
        var width = Math.Min(620f * _size, _scene.Size.X * _scale) - 16f;
        _heading.LineWidth = _about.LineWidth = Math.Max(160f, width);
        var top = middle.Y + half.Y * 0.95f + 31f;
        var y = Centre(_heading, middle.X, top, shown);
        y = Centre(_about, middle.X, y + 2f, shown);
        SetPosition(_go, new Vector2(_origin.X + middle.X * _scale - _go.DesiredSize.X / 2f, _origin.Y + y * _scale));
        var bottom = y + (_go.Visible ? _go.DesiredSize.Y / _scale : 0f);
        _scene.Crowded = bottom > _scene.BodyY - 20f && Math.Abs(middle.X - _scene.Size.X / 2f) < _about.DesiredSize.X / _scale / 2f + 14f;
    }

    private static void Prepare(WGSceneWord word, bool visible, float alpha)
    {
        word.Visible = visible;
        word.Alpha = alpha;
        word.Disabled = alpha < 0.4f;
        word.Measure(Vector2Helpers.Infinity);
    }

    /// <summary>Puts a text's middle over a point. Returns where the next one goes under it.</summary>
    private float Centre(WGSceneText text, float x, float y, float alpha)
    {
        text.Visible = text.Text.Length > 0 && alpha > 0.01f;
        text.Alpha = alpha;
        if (text.Text.Length == 0)
            return y;

        text.Measure(Vector2Helpers.Infinity);
        SetPosition(text, new Vector2(_origin.X + x * _scale - text.DesiredSize.X / 2f, _origin.Y + y * _scale));
        return y + text.DesiredSize.Y / _scale;
    }
}
