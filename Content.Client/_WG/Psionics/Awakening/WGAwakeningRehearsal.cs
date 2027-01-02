using System.Linq;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared.Eui;

namespace Content.Client._WG.Psionics.Awakening;

/// <summary>Answers a scene the way the server would, for looking at it without changing anybody.</summary>
public sealed class WGAwakeningRehearsal(WGPsionicChoiceState state, List<WGPsionicQuestionPrototype> questions)
{
    public WGPsionicChoiceState State { get; private set; } = state;

    /// <summary>Takes in what the scene says. True when there is a new state to show.</summary>
    public bool Answer(EuiMessageBase message)
    {
        var next = new WGPsionicChoiceState { Step = State.Step, Disciplines = State.Disciplines, Leaning = State.Leaning, Price = State.Price };
        switch (message)
        {
            case WGPsionicAnswersMessage answers:
                next.Leaning = WGPsionicAwakening.Leaning(questions, answers.Answers);
                break;
            case WGPsionicChoiceMessage choice:
                next.Taken = choice.Discipline;
                break;
            case WGPsionicReleaseMessage release:
                next.Step = State.Disciplines.Count > 1 ? WGPsionicPathStep.Second : WGPsionicPathStep.First;
                next.Released = release.Discipline;
                next.Disciplines = WGAwakeningSky.Order.Select(id => id.Id)
                    .Where(id => id == release.Discipline || !State.Disciplines.Contains(id))
                    .ToList();
                break;
            default:
                return false;
        }

        State = next;
        return true;
    }
}
