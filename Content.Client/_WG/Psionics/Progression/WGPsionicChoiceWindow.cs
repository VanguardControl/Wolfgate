using System.Linq;
using System.Numerics;
using Content.Client._WG.Psionics.Awakening;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared.Eui;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Psionics.Progression;

/// <summary>
/// The awakening as an ordinary window, for players who keep their eyes open: the same questions, paths and words as the
/// scene, one page after another.
/// </summary>
public sealed partial class WGPsionicChoiceWindow : DefaultWindow, IWGPsionicPaths
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IEntityManager _entMan = default!;

    private const float TextWidth = 600f;

    private readonly List<WGPsionicQuestionPrototype> _questions;
    private readonly List<int> _answers = new();
    private readonly BoxContainer _page;
    private WGPsionicChoiceState _state = new();
    private string? _picked;
    private bool _over;

    public event Action<EuiMessageBase>? OnSay;
    public event Action? OnLeave;

    public WGPsionicChoiceWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("wg-awakening-window");
        MinSize = new Vector2(560, 460);
        _questions = WGPsionicAwakening.Questions(_proto);
        _page = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8, Margin = new Thickness(8) };
        Contents.AddChild(new ScrollContainer { HScrollEnabled = false, Children = { _page } });
        OnClose += () =>
        {
            if (!_over)
                OnLeave?.Invoke();
            _over = true;
        };
    }

    public void Set(WGPsionicChoiceState state)
    {
        _state = state;
        _picked = null;
        Show();
    }

    public void Leave()
    {
        if (_over)
            return;

        // What came of it can still be read.
        _over = true;
        if (_state.Taken == null && _state.Released == null)
            Close();
    }

    private void Show()
    {
        _page.RemoveAllChildren();
        if (_state.Taken is { } taken)
            ShowTaken(taken);
        else if (_state.Released != null && _state.Disciplines.Count == 0)
            ShowEnd(Loc.GetString("wg-awakening-released"), Loc.GetString("wg-awakening-released-later"));
        else if (_state.Ask && _answers.Count < _questions.Count)
            ShowQuestion(_questions[_answers.Count]);
        else
            ShowPaths();
    }

    private void ShowQuestion(WGPsionicQuestionPrototype question)
    {
        Write(Loc.GetString("wg-awakening-window-question", ("number", _answers.Count + 1), ("total", _questions.Count)), true);
        Write(Loc.GetString(question.Question));
        for (var i = 0; i < question.Answers.Count; i++)
        {
            var answer = i;
            Press(Loc.GetString(question.Answers[i].Text), () =>
            {
                _answers.Add(answer);
                if (_answers.Count == _questions.Count)
                    OnSay?.Invoke(new WGPsionicAnswersMessage(_answers.ToList()));
                else
                    Show();
            });
        }
    }

    private void ShowPaths()
    {
        var own = _state.Step == WGPsionicPathStep.Own;
        Write(Loc.GetString(own ? "wg-awakening-own"
            : _state.Released != null ? "wg-awakening-sky-again"
            : _state.Step == WGPsionicPathStep.Second ? "wg-awakening-sky-second"
            : _state.Leaning == null ? "wg-awakening-sky-unasked"
            : "wg-awakening-sky"));

        var sprites = _entMan.System<SpriteSystem>();
        var group = new ButtonGroup();
        foreach (var id in _state.Disciplines)
        {
            if (!_proto.TryIndex<WGPsionicDisciplinePrototype>(id, out var discipline))
                continue;

            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
            if (discipline.Icon != null)
            {
                row.AddChild(new TextureRect
                {
                    Texture = sprites.Frame0(discipline.Icon), VerticalAlignment = VAlignment.Center,
                });
            }

            row.AddChild(new Label { Text = Loc.GetString(discipline.Name), VerticalAlignment = VAlignment.Center });
            if (id == _state.Leaning)
                row.AddChild(new Label { Text = Loc.GetString("wg-awakening-leaning"), StyleClasses = { "LabelSubText" }, VerticalAlignment = VAlignment.Center });
            var button = new Button { ToggleMode = true, Group = group, Pressed = id == _picked, Children = { row } };
            button.OnPressed += _ =>
            {
                _picked = id;
                Show();
            };
            _page.AddChild(button);
            if (id == _picked)
                ShowPicked(discipline, own);
        }

        if (_picked == null)
            Write(Loc.GetString("wg-awakening-window-pick"), true);
    }

    /// <summary>What to expect of the path that is pressed, right under it.</summary>
    private void ShowPicked(WGPsionicDisciplinePrototype discipline, bool own)
    {
        if (WGAwakeningSky.IndexOf(discipline.ID) is not (var path and >= 0))
            return;

        var picked = discipline.ID;
        var name = ("path", (object) Loc.GetString(discipline.Name));
        Write(Loc.GetString(WGAwakeningSky.Key(path)));
        Write(Loc.GetString($"{WGAwakeningSky.Key(path)}-about"), true);
        if (own)
        {
            Write(Loc.GetString("wg-awakening-release-plain", name));
            var price = Loc.GetString(_state.Price switch
            {
                WGPsionicPathPrice.Rank => "wg-awakening-price-rank",
                WGPsionicPathPrice.Guided => "wg-awakening-price-handler",
                _ => "wg-awakening-price-growth",
            }, name);
            Write(price, true);
            Settle(Loc.GetString("wg-awakening-release-yes", name), price, () => OnSay?.Invoke(new WGPsionicReleaseMessage(picked)));
            return;
        }

        Settle(Loc.GetString("wg-awakening-sure-yes", name), Loc.GetString("wg-awakening-sure-plain", name),
            () => OnSay?.Invoke(new WGPsionicChoiceMessage(picked)));
    }

    private void ShowTaken(string taken)
    {
        var path = WGAwakeningSky.IndexOf(taken);
        var name = ("path", (object) Loc.GetString(_proto.Index<WGPsionicDisciplinePrototype>(taken).Name));
        var first = WGAwakeningSky.Stars[Math.Max(0, path)][0].Power;
        ShowEnd(Loc.GetString(_state.Step == WGPsionicPathStep.Second ? "wg-awakening-done-second" : "wg-awakening-done", name),
            Loc.GetString("wg-awakening-done-power", ("power", Loc.GetString(_proto.Index(first).Name)), ("line", Loc.GetString($"wg-awakening-star-{first}"))));
    }

    private void ShowEnd(string title, string plain)
    {
        Write(title);
        Write(plain, true);
        Press(Loc.GetString("wg-awakening-window-close"), Close);
    }

    private void Write(string text, bool quiet = false)
    {
        var label = new RichTextLabel { MaxWidth = TextWidth, HorizontalAlignment = HAlignment.Left };
        label.SetMessage(text, null, quiet ? Color.FromHex("#a9b1c6") : Color.White);
        _page.AddChild(label);
    }

    /// <summary>A press that can't be taken back.</summary>
    private void Settle(string text, string warning, Action press)
    {
        var button = new WGWarnButton { Text = text, Warning = warning };
        button.OnConfirmed += _ => press();
        _page.AddChild(button);
    }

    private void Press(string text, Action press)
    {
        var button = new Button { Text = text, TextAlign = Label.AlignMode.Left };
        button.OnPressed += _ => press();
        _page.AddChild(button);
    }
}
