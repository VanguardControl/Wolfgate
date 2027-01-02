using System.Numerics;
using Content.Shared._WG.Psionics.Progression;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Progression;

/// <summary>The phantom's trial: its questions one at a time, and the answers it will take.</summary>
public sealed class WGPsionicPhantomWindow : DefaultWindow
{
    /// <summary>Raised with the answer the psion gave, counted as it was shown.</summary>
    public event Action<int>? OnAnswer;

    private readonly Label _count;
    private readonly RichTextLabel _question;
    private readonly BoxContainer _answers;

    public WGPsionicPhantomWindow()
    {
        Title = Loc.GetString("wg-psionics-phantom-title");
        MinSize = new Vector2(460, 320);

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Margin = new Thickness(8),
        };
        _count = new Label { StyleClasses = { "LabelSubText" } };
        box.AddChild(_count);
        _question = new RichTextLabel { VerticalExpand = true, MaxWidth = 520 };
        box.AddChild(_question);
        _answers = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
        box.AddChild(_answers);
        Contents.AddChild(box);
    }

    public void Set(WGPsionicPhantomState state)
    {
        _answers.RemoveAllChildren();
        if (state.Failed)
        {
            _count.Text = string.Empty;
            _question.SetMessage(FormattedMessage.FromMarkupPermissive(Loc.GetString("wg-psionics-phantom-failed"), out _));
            var leave = new Button { Text = Loc.GetString("wg-psionics-phantom-leave") };
            leave.OnPressed += _ => Close();
            _answers.AddChild(leave);
            return;
        }

        _count.Text = Loc.GetString("wg-psionics-phantom-count", ("asked", state.Asked), ("total", state.Total));
        var question = state.Literal ? FormattedMessage.EscapeText(state.Question) : Loc.GetString(state.Question);
        _question.SetMessage(FormattedMessage.FromMarkupPermissive(
            Loc.GetString("wg-psionics-phantom-asks", ("question", question)), out _));
        for (var i = 0; i < state.Answers.Count; i++)
        {
            var answer = i;
            var text = state.Literal ? state.Answers[i] : Loc.GetString(state.Answers[i]);
            var button = new Button { Text = text, HorizontalExpand = true };
            button.OnPressed += _ => OnAnswer?.Invoke(answer);
            _answers.AddChild(button);
        }
    }
}
