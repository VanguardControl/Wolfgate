using Content.Server.EUI;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared.Eui;
using Robust.Shared.Random;

namespace Content.Server._WG.Psionics.Progression;

/// <summary>The relic's trial for one psion. The puzzle is kept here, so nothing the client sends can set it right.</summary>
public sealed class WGPsionicRelicEui(WGPsionicShrineSystem system, EntityUid psion, EntityUid shrine, int radius, ulong humming)
    : BaseEui
{
    private ulong _humming = humming;
    private int _touches;

    public override void Opened()
    {
        StateDirty();
    }

    public override void Closed()
    {
        system.TrialClosed(psion, this);
    }

    public override EuiStateBase GetNewState()
    {
        return new WGPsionicRelicState(radius, _humming, _touches, _humming == 0UL);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is not WGPsionicRelicPressMessage press || _humming == 0UL || Player.AttachedEntity != psion)
            return;

        if (!system.InReach(psion, shrine))
        {
            Close();
            return;
        }

        if (press.Cell < 0 || press.Cell >= WGPsionicRelicPuzzle.Count(radius))
            return;

        _humming = WGPsionicRelicPuzzle.Press(_humming, press.Cell, radius);
        _touches++;
        if (_humming == 0UL)
            system.Passed(psion, shrine);
        else
            StateDirty();
    }
}

/// <summary>A server-side question with either Fluent keys or plain text supplied by the operator.</summary>
public readonly record struct WGPsionicAsked(string Question, List<string> Answers, int Right, bool Literal = false)
{
    /// <summary>Shuffle a copy so a later trial still uses the original answer key.</summary>
    public WGPsionicAsked Shuffled(IRobustRandom random)
    {
        var choices = new List<string>(Answers);
        random.Shuffle(choices);
        return this with { Answers = choices, Right = choices.IndexOf(Answers[Right]) };
    }
}

/// <summary>The phantom's trial for one psion: a few questions, and every one answered rightly.</summary>
public sealed class WGPsionicPhantomEui(WGPsionicShrineSystem system, EntityUid psion, EntityUid shrine, List<WGPsionicAsked> questions)
    : BaseEui
{
    private int _asked;
    private bool _failed;

    public override void Opened()
    {
        StateDirty();
    }

    public override void Closed()
    {
        system.TrialClosed(psion, this);
    }

    public override EuiStateBase GetNewState()
    {
        var question = questions[Math.Min(_asked, questions.Count - 1)];
        return new WGPsionicPhantomState(_asked + 1, questions.Count, question.Question, question.Answers, false, _failed, question.Literal);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is not WGPsionicPhantomAnswerMessage answer || _failed || _asked >= questions.Count || Player.AttachedEntity != psion)
            return;

        if (!system.InReach(psion, shrine))
        {
            Close();
            return;
        }

        if (answer.Answer != questions[_asked].Right)
        {
            _failed = true;
            system.Failed(psion, shrine);
            StateDirty();
            return;
        }

        _asked++;
        if (_asked >= questions.Count)
            system.Passed(psion, shrine);
        else
            StateDirty();
    }
}

/// <summary>A psion's awakening: the questions, the paths, choosing one and letting one go. The rules are the shrine system's.</summary>
public sealed class WGPsionicChoiceEui(WGPsionicShrineSystem system, EntityUid psion, WGPsionicPathPlace place, bool own) : BaseEui
{
    private bool _own = own;
    private WGPsionicPathStep _step;
    private string? _taken;
    private string? _released;

    public override void Opened()
    {
        StateDirty();
    }

    public override void Closed()
    {
        system.TrialClosed(psion, this);
    }

    public override EuiStateBase GetNewState()
    {
        var state = system.Paths(psion, place, _own);
        if (_taken != null)
            state.Step = _step;
        else
            _step = state.Step;

        // What is left once a path is gone is only shown to choose another.
        if (_released != null && state.Step == WGPsionicPathStep.Own)
            state.Disciplines.Clear();

        state.Taken = _taken;
        state.Released = _released;
        return state;
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (Player.AttachedEntity != psion || _taken != null || IsShutDown)
            return;

        switch (msg)
        {
            case WGPsionicAnswersMessage answers:
                system.Answered(psion, answers.Answers);
                break;
            case WGPsionicChoiceMessage choice:
                if (system.Chosen(psion, choice.Discipline, _step == WGPsionicPathStep.Second))
                    _taken = choice.Discipline;
                break;
            case WGPsionicReleaseMessage release when _released == null:
                if (!system.Release(psion, release.Discipline, place))
                {
                    Close();
                    return;
                }

                _released = release.Discipline;
                _own = false;
                break;
            default:
                return;
        }

        StateDirty();
    }
}
