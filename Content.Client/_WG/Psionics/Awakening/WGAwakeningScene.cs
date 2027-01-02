using System.Linq;
using System.Numerics;
using Content.Client._WG.Psionics.Mind;
using Content.Client._WG.Psionics.Progression;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared.Eui;

namespace Content.Client._WG.Psionics.Awakening;

/// <summary>Where the scene has got to.</summary>
public enum WGAwakeningStage : byte
{
    /// <summary>The eyes are open, and there is a word to close them.</summary>
    Room,
    /// <summary>Inside, with nothing to do but read.</summary>
    Fall,
    Ask,
    Sky,
    /// <summary>One path chosen, to be said again.</summary>
    Sure,
    /// <summary>The path's stars come to the body.</summary>
    Join,
    Done,
    /// <summary>One path about to be let go.</summary>
    Release,
    /// <summary>Its stars go out.</summary>
    Fading,
    /// <summary>The eyes are open again.</summary>
    End,
}

/// <summary>A line from <c>awakening.ftl</c> and what it is filled in with.</summary>
public sealed record WGAwakeningLine(string Key, params (string, object)[] Args);

/// <summary>Something that can be answered with a click.</summary>
public sealed record WGAwakeningAct(WGAwakeningLine Text, Action Press, bool Main = false);

/// <summary>A constellation's place in the sky, and how it is doing there.</summary>
public sealed class WGAwakeningCell
{
    public float Left;
    public float Top;
    public float Width;
    public float Height;
    public float Shown;
    public float ShownAim;

    /// <summary>How much it answers to being pointed at, 0 to 1.</summary>
    public float Near;

    /// <summary>How far it is opened, 0 to 1.</summary>
    public float Hot;

    /// <summary>How far its stars have come out, 0 to 1.</summary>
    public float Born;
}

/// <summary>What is left of an answer: a light that goes to the constellation it found.</summary>
public sealed class WGAwakeningLight
{
    public Vector2 From;
    public Vector2 To;
    public float Flown;
    public float Gone;
    public bool Going;
}

/// <summary>A drop of light from a star that went out.</summary>
public sealed class WGAwakeningSpark
{
    public Vector2 At;
    public float Speed;
    public float Alpha;
}

/// <summary>
/// The awakening itself: what is asked, what is answered and where everything is. It has no words and draws nothing: the
/// words are in <c>awakening.ftl</c> and shown by <see cref="WGAwakeningView"/>, the picture is
/// <see cref="WGAwakeningOverlay"/>'s. What is chosen is only ever asked of the server.
/// </summary>
public sealed class WGAwakeningScene : IWGPsionicPaths
{
    private const float ShutSeconds = 0.8f;
    private const float OpenSeconds = 0.5f;
    private const float StartleSeconds = 0.12f;

    /// <summary>How near the pointer has to be to a star, in game pixels. An opened one is a ring of 14.</summary>
    private const float StarReach = 16f;

    /// <summary>How wide they stand, against the height of the picture. On a wide screen they stay together.</summary>
    private const float Breadth = 1.04f;

    /// <summary>The most room Mend has between the others, in game pixels.</summary>
    private const float Between = 100f;

    private readonly List<(float At, Action Do)> _timers = new();
    private readonly List<WGPsionicQuestionPrototype> _questions;
    private readonly System.Random _random = new();
    private Action? _after;
    private float _lidFrom = 1f;
    private float _lidTo = 1f;
    private float _lidDone = 1f;
    private float _lidSeconds = OpenSeconds;
    private bool _begun;
    private bool _waiting;
    private bool _again;
    private bool _over;

    public event Action<EuiMessageBase>? OnSay;
    public event Action? OnLeave;

    /// <summary>A star or a heartbeat to be heard: a star from 0 to 6, or -1 for the heart.</summary>
    public event Action<int>? OnSound;

    public WGPsionicChoiceState Given { get; private set; } = new();
    public WGAwakeningStage Stage { get; private set; } = WGAwakeningStage.Room;

    public readonly WGAwakeningCell[] Cells = WGAwakeningSky.Order.Select(_ => new WGAwakeningCell()).ToArray();
    public readonly List<int> Answers = new();
    public readonly List<WGAwakeningAct> Acts = new();
    public readonly List<WGAwakeningLight> Lights = new();
    public readonly List<WGAwakeningSpark> Sparks = new();

    /// <summary>How far the answers lean towards each discipline, which shapes the cloud round the body.</summary>
    public readonly float[] Soul = new float[WGAwakeningSky.Order.Length];
    public float SoulShown;

    public WGAwakeningLine? Title;
    public WGAwakeningLine? Plain;
    public WGAwakeningLine? Note;

    /// <summary>When the title last changed, for the words to fade in by.</summary>
    public float SaidAt;

    public Vector2 Size { get; private set; } = new(672f, 480f);
    public float Time { get; private set; }

    /// <summary>Where the constellations begin, from the left.</summary>
    public float Side => (Size.X - Math.Min(Size.X, Size.Y * Breadth)) / 2f;

    /// <summary>With reduced motion nothing drifts, and what has to move is quick.</summary>
    public bool Calm;

    /// <summary>Whether the inside is what shows, behind whatever the lids leave free.</summary>
    public bool Inside { get; private set; }

    /// <summary>How far open the lids are, 0 to 1.</summary>
    public float Eyes { get; private set; } = 1f;

    /// <summary>Eyes open again and nothing left to do.</summary>
    public bool Finished { get; private set; }

    /// <summary>Pain, over the room that comes back.</summary>
    public float Flash { get; private set; }

    /// <summary>The constellation being pointed at while all of them show, or -1.</summary>
    public int Near { get; private set; } = -1;

    /// <summary>The constellation being looked at, alone, or -1.</summary>
    public int Open { get; private set; } = -1;

    /// <summary>The star being looked at in it, or -1.</summary>
    public int Star { get; private set; } = -1;

    /// <summary>The path that is being taken, was taken or is being let go, or -1.</summary>
    public int Mine { get; private set; } = -1;

    /// <summary>The path the answers leaned towards, or -1.</summary>
    public int Leaning => WGAwakeningSky.IndexOf(Given.Leaning);

    public int HotAnswer { get; private set; } = -1;
    public int HotAct { get; private set; } = -1;

    /// <summary>How far a chosen path's stars have come to the body.</summary>
    public float Joined { get; private set; }

    /// <summary>What is left of a path that is being let go.</summary>
    public float Left { get; private set; } = 1f;

    public float BodyY { get; private set; } = 240f;

    /// <summary>The body makes way when the words reach down to it.</summary>
    public float BodyFaded { get; private set; }

    /// <summary>Set by the words when they need the room the body has.</summary>
    public bool Crowded;

    /// <summary>A path is being taken or let go right now. What the chat has to say about it can wait.</summary>
    public bool Settling => Stage is WGAwakeningStage.Join or WGAwakeningStage.Fading
        || Stage is WGAwakeningStage.Sure or WGAwakeningStage.Release && Acts.Count == 0;

    /// <summary>Whether there is only one path to look at, and nothing to go back to from it.</summary>
    private bool Lone => Given is { Step: WGPsionicPathStep.Own, Disciplines.Count: 1 };

    /// <summary>Whether one constellation is opened that can be closed again.</summary>
    public bool CanClose => Stage == WGAwakeningStage.Sky && Open >= 0 && !Lone;

    public int Question => Answers.Count;
    public WGPsionicQuestionPrototype? Asking => Stage == WGAwakeningStage.Ask && Question < _questions.Count ? _questions[Question] : null;
    public Vector2 Body => new(MathF.Floor(Size.X / 2f), MathF.Floor(BodyY));

    /// <param name="questions">What there is to ask, in order.</param>
    public WGAwakeningScene(List<WGPsionicQuestionPrototype> questions)
    {
        _questions = questions;
    }

    /// <summary>Whether a constellation shows at all.</summary>
    public bool Shows(int i) => Given.Step != WGPsionicPathStep.Own || Can(i);

    /// <summary>Whether a constellation can be chosen, or let go.</summary>
    public bool Can(int i) => i >= 0 && Given.Disciplines.Contains(WGAwakeningSky.Order[i]);

    /// <summary>Whether a constellation is one they already have, while they choose another.</summary>
    public bool Yours(int i) => Stage == WGAwakeningStage.Sky && Given.Step != WGPsionicPathStep.Own && !Can(i);

    // What the server says.

    public void Set(WGPsionicChoiceState state)
    {
        var before = Given;
        Given = state;
        if (_over)
            return;

        if (!_begun)
        {
            _begun = true;
            Begin();
        }
        else if (state.Taken != null && before.Taken == null)
        {
            Join(WGAwakeningSky.IndexOf(state.Taken));
        }
        else if (state.Released != null && before.Released == null)
        {
            Fade();
        }
        else if (_waiting)
        {
            // Whatever came of the answers, this is where they lead.
            _waiting = false;
            After(0.9f, Sky);
        }
        else if (Stage == WGAwakeningStage.Sure && Acts.Count == 0)
        {
            // The choice wasn't theirs to make any more.
            Sky();
        }
    }

    /// <summary>The server has ended it. A path already taken is still shown to its end.</summary>
    public void Leave()
    {
        if (Stage is not (WGAwakeningStage.Join or WGAwakeningStage.Done))
            Wake(false);
    }

    private void Begin()
    {
        BodyY = BodyAt();
        // Somebody who came to look at their paths has already decided to close their eyes.
        if (Given.Step == WGPsionicPathStep.Own && Given.Price != WGPsionicPathPrice.Guided)
        {
            Shut();
            return;
        }

        Say(null, new("wg-awakening-room"));
        Acts.Add(new(new("wg-awakening-close"), Shut, true));
    }

    // From one stage to the next.

    private void To(WGAwakeningStage stage)
    {
        Stage = stage;
        _timers.Clear();
        Acts.Clear();
        HotAct = HotAnswer = -1;
        Near = Star = -1;
        Note = null;
        Aim();
    }

    private void Say(WGAwakeningLine? title, WGAwakeningLine? plain = null)
    {
        Title = title;
        Plain = plain;
        SaidAt = Time;
    }

    private void Act(params WGAwakeningAct[] acts)
    {
        Acts.Clear();
        Acts.AddRange(acts);
    }

    private void After(float seconds, Action what) => _timers.Add((Time + (Calm ? seconds * 0.6f : seconds), what));

    private void Lids(float to, float seconds, Action? after = null)
    {
        _lidFrom = Eyes;
        _lidTo = to;
        _lidDone = 0f;
        _lidSeconds = Calm ? 0.2f : seconds;
        _after = after;
    }

    /// <summary>Closes the eyes, from the room.</summary>
    public void Shut()
    {
        if (Stage != WGAwakeningStage.Room || _lidDone < 1f)
            return;

        Acts.Clear();
        Say(null);
        Lids(0f, ShutSeconds, () =>
        {
            Inside = true;
            Eyes = 1f;
            _lidTo = 1f;
            if (Given.Step == WGPsionicPathStep.Own)
            {
                To(WGAwakeningStage.Fall);
                After(0.4f, Sky);
                return;
            }

            To(WGAwakeningStage.Fall);
            Fallen(1);
            After(1.7f, () => Fallen(2));
            After(3.4f, () => Fallen(3));
            After(5.4f, Next);
        });
    }

    private void Fallen(int line)
    {
        Say(new($"wg-awakening-fall-{line}"));
        OnSound?.Invoke(-1);
    }

    /// <summary>Starts in the middle, for looking at one part of it.</summary>
    public void Skip(int question)
    {
        Inside = true;
        Eyes = _lidTo = _lidDone = 1f;
        Answers.Clear();
        for (var i = 0; i < Math.Min(question, _questions.Count - 1) && Given.Ask; i++)
        {
            Answers.Add(i % _questions[i].Answers.Count);
        }

        Weigh();
        Next();
    }

    private void Next()
    {
        if (Given.Ask && Question < _questions.Count)
            Ask();
        else
            Sky();
    }

    private void Ask()
    {
        To(WGAwakeningStage.Ask);
        Say(new(_questions[Question].Question));
    }

    /// <summary>Where an answer stands: beside the body, in two columns.</summary>
    public Vector2 AnswerAt(int i)
    {
        var rows = ((Asking?.Answers.Count ?? 4) + 1) / 2;
        var high = rows switch { 1 => 0.51f, 2 => 0.36f + i / 2 * 0.3f, _ => 0.31f + i / 2 * 0.2f };
        return new Vector2(Size.X / 2f + (i % 2 == 0 ? -1f : 1f) * Math.Min(95f, Size.X * 0.15f), Size.Y * high + 8f);
    }

    public void Answer(int i)
    {
        if (Asking is not { } question || i < 0 || i >= question.Answers.Count)
            return;

        var place = Question - (_questions.Count - 1) / 2f;
        Lights.Add(new WGAwakeningLight { From = AnswerAt(i), To = new Vector2(Size.X / 2f + place * 30f, 16f + Math.Abs(place) * 3f) });
        OnSound?.Invoke(Question % 7);
        Answers.Add(i);
        Weigh();
        Say(null);
        if (Question < _questions.Count)
        {
            To(WGAwakeningStage.Fall);
            After(0.7f, Ask);
            return;
        }

        To(WGAwakeningStage.Fall);
        _waiting = true;
        OnSay?.Invoke(new WGPsionicAnswersMessage(Answers.ToList()));
    }

    private void Weigh()
    {
        Array.Clear(Soul);
        foreach (var (discipline, score) in WGPsionicAwakening.Scores(_questions, Answers))
        {
            if (WGAwakeningSky.IndexOf(discipline) is var i and >= 0)
                Soul[i] = score;
        }
    }

    private void Sky()
    {
        To(WGAwakeningStage.Sky);
        Open = Star = -1;
        Mine = -1;
        Aim();
        foreach (var light in Lights)
        {
            light.Going = Leaning >= 0;
        }

        if (Leaning < 0)
            Lights.Clear();
        Say(new(Given.Step == WGPsionicPathStep.Own ? "wg-awakening-own"
            : _again && Answers.Count == 0 ? "wg-awakening-sky-again"
            : Given.Step == WGPsionicPathStep.Second ? "wg-awakening-sky-second"
            : Leaning < 0 ? "wg-awakening-sky-unasked"
            : "wg-awakening-sky"));
        // A lone path has nothing to be picked out from.
        if (Lone)
            LookAt(WGAwakeningSky.IndexOf(Given.Disciplines[0]));
    }

    /// <summary>Opens a constellation over all of the picture, or closes it again.</summary>
    public void LookAt(int i)
    {
        if (Stage != WGAwakeningStage.Sky || Open == i || i >= 0 && !Shows(i) || i < 0 && Lone)
            return;

        Open = i;
        Near = Star = -1;
        Aim();
        if (i >= 0)
            OnSound?.Invoke(i);
    }

    /// <summary>Takes the path being looked at one step further.</summary>
    public void Go()
    {
        if (Stage != WGAwakeningStage.Sky || !Can(Open))
            return;

        Mine = Open;
        var path = Path(Mine);
        if (Given.Step == WGPsionicPathStep.Own)
        {
            To(WGAwakeningStage.Release);
            Say(new("wg-awakening-release", path), new("wg-awakening-release-plain", path));
            Note = new(Given.Price switch
            {
                WGPsionicPathPrice.Rank => "wg-awakening-price-rank",
                WGPsionicPathPrice.Guided => "wg-awakening-price-handler",
                _ => "wg-awakening-price-growth",
            }, path);
            Act(new(new("wg-awakening-release-yes", path), () => Ask(new WGPsionicReleaseMessage(WGAwakeningSky.Order[Mine])), true),
                new(new("wg-awakening-release-no", path), Keep));
        }
        else
        {
            To(WGAwakeningStage.Sure);
            Say(new("wg-awakening-sure", path), new("wg-awakening-sure-plain", path));
            Act(new(new("wg-awakening-sure-yes", path), () => Ask(new WGPsionicChoiceMessage(WGAwakeningSky.Order[Mine])), true),
                new(new("wg-awakening-sure-no", path), Sky));
        }

        OnSound?.Invoke(-1);
    }

    /// <summary>Asks the server, once. It answers with a new state, or ends the scene.</summary>
    private void Ask(EuiMessageBase message)
    {
        Acts.Clear();
        OnSay?.Invoke(message);
    }

    private void Keep()
    {
        var mine = Mine;
        To(WGAwakeningStage.Done);
        Mine = mine;
        Joined = 1f;
        Say(new("wg-awakening-kept", Path(mine)));
        Finish(mine);
    }

    private void Join(int path)
    {
        Mine = Open = path;
        To(WGAwakeningStage.Join);
        Say(null);
        for (var i = 0; i < WGAwakeningSky.Stars[path].Length; i++)
        {
            var note = i + path;
            After(0.25f + i * 0.22f, () => OnSound?.Invoke(note));
        }

        After(3f, () =>
        {
            To(WGAwakeningStage.Done);
            Say(new(Given.Step == WGPsionicPathStep.Second ? "wg-awakening-done-second" : "wg-awakening-done", Path(path)));
            Finish(path);
            OnSound?.Invoke(-1);
        });
    }

    private void Finish(int path)
    {
        Array.Clear(Soul);
        Soul[path] = 3f;
        var first = WGAwakeningSky.Stars[path][0].Power;
        Note = new("wg-awakening-done-power", ("power", new WGAwakeningPower(first)), ("line", new WGAwakeningLine($"wg-awakening-star-{first}")));
        Act(new WGAwakeningAct(new("wg-awakening-open"), () => Wake(false), true));
    }

    /// <summary>A path was let go: its stars go out, the deepest first.</summary>
    private void Fade()
    {
        var mine = Mine;
        To(WGAwakeningStage.Fading);
        Mine = Open = mine;
        Aim();
        Say(null);
        OnSound?.Invoke(-1);
    }

    private void Faded()
    {
        To(WGAwakeningStage.Fall);
        Mine = Open = -1;
        Left = 1f;
        _again = true;
        foreach (var cell in Cells)
        {
            cell.Born = cell.Shown = cell.Hot = 0f;
        }

        var more = Given.Disciplines.Count > 0;
        Say(new("wg-awakening-released"), more ? null : new("wg-awakening-released-later"));
        if (more)
            After(2.2f, Next);
        else
            Act(new WGAwakeningAct(new("wg-awakening-open"), () => Wake(false), true));
    }

    /// <summary>Opens the eyes, whatever is going on. Startled, they fly open.</summary>
    public void Wake(bool startled)
    {
        if (_over)
            return;

        _over = true;
        OnLeave?.Invoke();
        Lights.Clear();
        if (!Inside)
        {
            // Never closed, or not yet: they only have to stop closing.
            To(WGAwakeningStage.End);
            Say(null);
            Lids(1f, startled ? StartleSeconds : OpenSeconds, () => Finished = true);
            if (startled)
                Hurt();
            return;
        }

        if (startled)
        {
            Inside = false;
            Eyes = 0f;
            To(WGAwakeningStage.End);
            Hurt();
            Lids(1f, StartleSeconds);
            return;
        }

        Acts.Clear();
        _timers.Clear();
        Lids(0f, ShutSeconds, () =>
        {
            Inside = false;
            To(WGAwakeningStage.End);
            Say(null);
            Lids(1f, OpenSeconds, () => Finished = true);
        });
    }

    /// <summary>Whatever showed it has gone.</summary>
    public void Drop()
    {
        if (_over)
            return;

        _over = true;
        OnLeave?.Invoke();
    }

    private void Hurt()
    {
        Flash = 1f;
        _timers.Clear();
        Say(new("wg-awakening-hurt"), new("wg-awakening-hurt-plain"));
        _timers.Add((Time + 4f, () => Finished = true));
        _after = null;
    }

    private static (string, object) Path(int i) => ("path", new WGAwakeningPath(i));

    // The pointer and the keys.

    /// <summary>The pointer is somewhere over the picture, given in game pixels, or has left it.</summary>
    public void Point(Vector2? at)
    {
        if (Asking is { } question)
        {
            HotAnswer = -1;
            for (var i = 0; i < question.Answers.Count; i++)
            {
                if (at is { } near && (AnswerAt(i) - near).LengthSquared() < StarReach * StarReach)
                    HotAnswer = i;
            }
        }

        if (Stage != WGAwakeningStage.Sky)
            return;

        if (Open >= 0)
            Star = at is { } star ? StarAt(star) : -1;
        else
            Near = at is { } point ? CellAt(point) : -1;
    }

    private int CellAt(Vector2 point)
    {
        // The last one stands over the edges of its neighbours.
        return Array.FindLastIndex(Cells, cell => cell.ShownAim > 0f
            && point.X >= cell.Left && point.X < cell.Left + cell.Width
            && point.Y >= cell.Top && point.Y < cell.Top + cell.Height);
    }

    private int StarAt(Vector2 point)
    {
        if (Cells[Open].Hot < 0.5f)
            return -1;

        var best = -1;
        var nearest = StarReach * StarReach;
        for (var i = 0; i < WGAwakeningSky.Stars[Open].Length; i++)
        {
            var far = (StarPlace(Open, i) - point).LengthSquared();
            if (far >= nearest)
                continue;

            nearest = far;
            best = i;
        }

        return best;
    }

    /// <summary>A click on the picture itself, away from any word.</summary>
    public void Press()
    {
        if (Stage == WGAwakeningStage.Sky && Near >= 0)
            LookAt(Near);
        else if (Stage == WGAwakeningStage.Ask)
            Answer(HotAnswer);
        else if (Stage == WGAwakeningStage.Fall && !_waiting && !_again && Given.Step != WGPsionicPathStep.Own && Answers.Count == 0)
            Next();
    }

    public void HoverAnswer(int i) => HotAnswer = i;

    public void HoverAct(int i) => HotAct = i;

    /// <summary>The arrow keys: among the constellations, from one opened to the next, along its stars, or between the words.</summary>
    public void Nudge(int across, int down)
    {
        switch (Stage)
        {
            case WGAwakeningStage.Sky when Open >= 0 && down != 0:
                Star = Wrap(Star, -down, WGAwakeningSky.Stars[Open].Length);
                break;
            case WGAwakeningStage.Sky:
                var shown = Shown();
                if (Open >= 0)
                    LookAt(shown[Wrap(shown.IndexOf(Open), across, shown.Count)]);
                else if (Near >= 0)
                    Near = Beside(Near, across, down);
                else
                    Near = shown.Contains(Leaning) ? Leaning : shown[0];
                break;
            case WGAwakeningStage.Ask when Asking is { } question:
                HotAnswer = Wrap(HotAnswer, across + down * 2, question.Answers.Count);
                break;
            default:
                if (Acts.Count > 0)
                    HotAct = Wrap(HotAct, across + down, Acts.Count);
                break;
        }
    }

    /// <summary>The next constellation one way across the sky, or the same one again at its edge.</summary>
    private int Beside(int from, int across, int down)
    {
        var next = from;
        var nearest = float.MaxValue;
        foreach (var i in Shown())
        {
            var way = Middle(i) - Middle(from);
            var along = way.X * across + way.Y * down;
            var far = along + 3f * Math.Abs(way.X * down - way.Y * across);
            if (along < 1f || far >= nearest)
                continue;

            nearest = far;
            next = i;
        }

        return next;

        Vector2 Middle(int i) => new(Cells[i].Left + Cells[i].Width / 2f, Cells[i].Top + Cells[i].Height / 2f);
    }

    private static int Wrap(int at, int by, int count) => at < 0 ? 0 : ((at + by) % count + count) % count;

    /// <summary>The Enter key.</summary>
    public void Enter()
    {
        if (Stage == WGAwakeningStage.Sky && Open < 0)
            LookAt(Near);
        else if (Stage == WGAwakeningStage.Sky)
            Go();
        else if (Stage == WGAwakeningStage.Ask)
            Answer(HotAnswer);
        else if (Acts.Count > 0)
            Acts[Math.Clamp(HotAct, 0, Acts.Count - 1)].Press();
    }

    /// <summary>Escape: back to all of them first, then out.</summary>
    public void Escape()
    {
        if (Stage == WGAwakeningStage.Sure)
            Sky();
        else if (Stage == WGAwakeningStage.Release)
            Keep();
        else if (CanClose)
            LookAt(-1);
        else
            Wake(false);
    }

    // Where everything is.

    /// <summary>The picture says how much room there is.</summary>
    public void Framed(Vector2 size)
    {
        if ((size - Size).LengthSquared() < 1f)
            return;

        Size = size;
        Aim();
        BodyY = BodyAt();
    }

    private float BodyAt()
    {
        return Stage is WGAwakeningStage.Sky or WGAwakeningStage.Sure or WGAwakeningStage.Release or WGAwakeningStage.Fading
            ? Size.Y - 30f
            : MathF.Floor(Size.Y / 2f) + (Stage == WGAwakeningStage.Ask ? 8f : 0f);
    }

    private List<int> Shown() => Enumerable.Range(0, Cells.Length).Where(Shows).ToList();

    /// <summary>Two to a row on either side of the stream with Mend between them on it, or one of them alone.</summary>
    private void Aim()
    {
        var alone = Stage switch
        {
            WGAwakeningStage.Sky => Open,
            WGAwakeningStage.Sure or WGAwakeningStage.Join or WGAwakeningStage.Release or WGAwakeningStage.Fading => Mine,
            _ => -1,
        };
        for (var i = 0; i < Cells.Length; i++)
        {
            Cells[i].ShownAim = alone >= 0 ? i == alone ? 1f : 0f : Stage == WGAwakeningStage.Sky && Shows(i) ? 1f : 0f;
        }

        // Between the title and the feet of the body.
        var room = Size.Y - 54f;
        var shown = Shown();
        var between = shown.Count > 2 && shown.Remove(WGAwakeningSky.Mend);
        var rows = (shown.Count + 1) / 2;
        var width = Size.X / 2f - Side;
        var height = Math.Min(room / Math.Max(1, rows), Size.Y * 0.4f);
        for (var i = 0; i < shown.Count; i++)
        {
            var cell = Cells[shown[i]];
            cell.Left = Side + i % 2 * width;
            cell.Top = 20f + (room - rows * height) / 2f + i / 2 * height;
            cell.Width = width;
            cell.Height = height;
        }

        if (!between)
            return;

        var mend = Cells[WGAwakeningSky.Mend];
        mend.Width = Math.Min(Between, width * 0.6f);
        mend.Left = (Size.X - mend.Width) / 2f;
        mend.Top = 20f + (room - height) / 2f;
        mend.Height = height;
    }

    public (Vector2 Middle, Vector2 Half) Frame(int i) => WGAwakeningSky.Frame(i, Cells[i], Size);

    public Vector2 StarPlace(int path, int star)
    {
        var (middle, half) = Frame(path);
        var place = middle + WGAwakeningSky.Stars[path][star].At * half;
        if (!Calm && path != WGAwakeningSky.Stasis)
            place.Y += MathF.Sin(Time * 0.8f + star * 2f + path) * 1.1f;
        return place;
    }

    // The clock.

    public void Step(float seconds)
    {
        Time += seconds;
        Flash = Math.Max(0f, Flash - seconds * 1.6f);
        Blink(seconds);
        for (var i = 0; i < _timers.Count; i++)
        {
            if (Time < _timers[i].At)
                continue;

            var act = _timers[i].Do;
            _timers.RemoveAt(i);
            act();
            // What it did may have changed what is waiting.
            i = -1;
        }

        var rate = Calm ? 1f : Math.Min(1f, seconds * 6.5f);
        for (var i = 0; i < Cells.Length; i++)
        {
            var cell = Cells[i];
            cell.Shown += (cell.ShownAim - cell.Shown) * rate * 0.8f;
            cell.Hot += ((Open == i || Mine == i ? 1f : 0f) - cell.Hot) * rate;
            cell.Near += ((Near == i ? 1f : 0f) - cell.Near) * rate;
            if (cell.ShownAim > 0f)
                cell.Born = Math.Min(1f, cell.Born + seconds * (Calm ? 9f : 0.62f) * (1f - 0.09f * i));
        }

        BodyY += (BodyAt() - BodyY) * (Calm ? 1f : Math.Min(1f, seconds * 3f));
        BodyFaded += ((Stage == WGAwakeningStage.Sky && Crowded ? 1f : 0f) - BodyFaded) * rate;
        SoulShown += ((Stage is WGAwakeningStage.Ask or WGAwakeningStage.Fall or WGAwakeningStage.Done ? 1f : 0f) - SoulShown) * Math.Min(1f, seconds * 2.4f);
        Joined = Stage switch
        {
            WGAwakeningStage.Join => Math.Min(1f, Joined + seconds * (Calm ? 2f : 0.42f)),
            WGAwakeningStage.Done => 1f,
            _ => 0f,
        };

        MoveLights(seconds);
        if (Stage == WGAwakeningStage.Fading)
            LetFade(seconds);
        for (var i = Sparks.Count - 1; i >= 0; i--)
        {
            var spark = Sparks[i];
            spark.Speed -= seconds * 14f;
            spark.At.Y += spark.Speed * seconds;
            spark.Alpha -= seconds * 0.42f;
            if (spark.Alpha <= 0f)
                Sparks.RemoveAt(i);
        }
    }

    private void Blink(float seconds)
    {
        if (_lidDone >= 1f)
            return;

        _lidDone = Math.Min(1f, _lidDone + seconds / _lidSeconds);
        var way = _lidTo <= 0f && !Calm ? WGMindState.Falling(_lidDone) : WGMindState.Ease(_lidDone);
        Eyes = _lidFrom + (_lidTo - _lidFrom) * way;
        if (_lidDone < 1f || _after is not { } after)
            return;

        _after = null;
        after();
    }

    private void MoveLights(float seconds)
    {
        for (var i = Lights.Count - 1; i >= 0; i--)
        {
            var light = Lights[i];
            light.Flown = Math.Min(1f, light.Flown + seconds * (Calm ? 9f : 0.8f));
            if (!light.Going)
                continue;

            light.Gone += seconds * (Calm ? 9f : 0.75f);
            if (light.Gone > 1.2f)
                Lights.RemoveAt(i);
        }
    }

    private void LetFade(float seconds)
    {
        var before = Left;
        Left = Math.Max(0f, Left - seconds * (Calm ? 2f : 0.3f));
        var stars = WGAwakeningSky.Stars[Mine];
        for (var i = 0; i < stars.Length; i++)
        {
            var goes = (4 - stars[i].Depth) / 4.6f + 0.12f;
            if (before < goes || Left >= goes)
                continue;

            var at = StarPlace(Mine, i);
            for (var n = 0; n < 7; n++)
            {
                Sparks.Add(new WGAwakeningSpark
                {
                    At = at + new Vector2(_random.NextSingle() * 12f - 6f, _random.NextSingle() * 8f - 4f),
                    Speed = -6f - _random.NextSingle() * 10f,
                    Alpha = 0.9f,
                });
            }

            OnSound?.Invoke(6 - stars[i].Depth);
        }

        if (Left <= 0f)
            Faded();
    }
}

/// <summary>Stands for a path's name in a line, so that it is looked up when the line is.</summary>
public sealed record WGAwakeningPath(int Path);

/// <summary>Stands for a power's name in a line.</summary>
public sealed record WGAwakeningPower(string Power);
