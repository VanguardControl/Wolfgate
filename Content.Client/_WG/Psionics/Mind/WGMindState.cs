namespace Content.Client._WG.Psionics.Mind;

/// <summary>How far down their own mind an Esper is.</summary>
public enum WGMindPlace : byte
{
    /// <summary>The room, felt instead of seen.</summary>
    Room = 1,
    /// <summary>Themselves: their powers in shells round the body.</summary>
    Self = 2,
    /// <summary>What they are becoming: ranks, disciplines and the pull of a shrine.</summary>
    Under = 3,
    /// <summary>Beside themselves: their colour and their habits.</summary>
    Habits = 4,
}

/// <summary>The moving parts of the mind: lids, depth, the pulse and the cracks. Nothing of the engine, so it can be tested alone.</summary>
public sealed class WGMindState
{
    public const float CloseSeconds = 0.6f;
    public const float OpenSeconds = 0.42f;
    public const float StartleSeconds = 0.22f;

    /// <summary>Seconds between two pulses while the Esper is in the room.</summary>
    public const float BeatSeconds = 4.4f;

    /// <summary>How fast a pulse goes out, in game pixels a second.</summary>
    private const float PulseSpeed = 230f;

    private const float DarkSeconds = 0.9f;

    private float _from = 1f;
    private float _to = 1f;
    private float _moved = 1f;
    private float _moving = OpenSeconds;
    private float _beat;
    private WGMindPlace _bound = WGMindPlace.Room;

    /// <summary>Reduced motion: the lids are open or shut, and nothing travels.</summary>
    public bool Calm;

    /// <summary>Whether the lids have met and the mind is what shows.</summary>
    public bool Shut { get; private set; }

    public WGMindPlace Place { get; private set; } = WGMindPlace.Room;

    /// <summary>How far open the lids are, 0 to 1.</summary>
    public float Eyes { get; private set; } = 1f;

    /// <summary>The place, followed smoothly: 1 the room, 2 oneself, 3 underneath.</summary>
    public float Level { get; private set; } = 1f;

    /// <summary>Seconds of mind time, which everything drawn moves by.</summary>
    public float Time { get; private set; }

    /// <summary>Seconds since the shells began to open out.</summary>
    public float Born { get; private set; }

    /// <summary>Seconds since the lids met.</summary>
    public float Inside { get; private set; }

    /// <summary>How far out the last pulse is, in game pixels, or under 0.</summary>
    public float Ripple { get; private set; } = -1f;

    /// <summary>How far the cracks reach, 0 to 1.</summary>
    public float Crack { get; private set; }

    /// <summary>Pain, over the room that comes back.</summary>
    public float Flash { get; private set; }

    public bool Moving => _moved < 1f;

    /// <summary>Eyes open and staying open.</summary>
    public bool Awake => !Shut && _to >= 1f;

    /// <summary>What is left of the dark after the lids met, 0 to 1.</summary>
    public float Dark => Calm || !Shut ? 0f : 1f - Ease(Inside / DarkSeconds);

    /// <summary>How much of the ordinary interface shows.</summary>
    public float Hud => Shut ? 0f : Eyes;

    public void Close(WGMindPlace place)
    {
        if (!Awake)
            return;

        _bound = place;
        Move(0f, CloseSeconds);
    }

    /// <summary>Opens the eyes; startled, they fly open. Pain flashes over the room they open on.</summary>
    public void Open(bool startled = false, bool pain = false)
    {
        if (Awake)
            return;

        Shut = false;
        if (pain)
            Flash = 1f;
        Move(1f, startled ? StartleSeconds : OpenSeconds);
    }

    public void Go(WGMindPlace place)
    {
        if (!Shut || Place == place)
            return;

        if (place == WGMindPlace.Self && Place != WGMindPlace.Habits)
            Born = 0f;
        Place = place;
    }

    /// <summary>Sends out a pulse.</summary>
    public void Beat()
    {
        Ripple = 1f;
        _beat = 0f;
    }

    /// <summary>Moves everything on. The cracks grow towards <paramref name="crack"/>. True on the step a pulse starts.</summary>
    public bool Step(float seconds, float crack)
    {
        Time += seconds;
        if (_moved < 1f)
        {
            _moved = Calm ? 1f : Math.Min(1f, _moved + seconds / _moving);
            Eyes = _from + (_to - _from) * (_to < 0.5f ? Falling(_moved) : Ease(_moved));
            if (_moved >= 1f && _to < 0.5f)
            {
                Shut = true;
                Eyes = 0f;
                Inside = 0f;
                Place = _bound;
                Level = MathF.Min((float) _bound, 3f);
                if (_bound == WGMindPlace.Habits)
                    Level = 2f;
                Born = 0f;
                Beat();
                return true;
            }
        }

        Flash = Math.Max(0f, Flash - seconds * 2.2f);
        Crack = Crack < crack ? Math.Min(crack, Crack + seconds * 3.2f) : Math.Max(crack, Crack - seconds * 4f);
        if (!Shut)
        {
            Ripple = -1f;
            return false;
        }

        Inside += seconds;
        var aim = Place == WGMindPlace.Habits ? 2f : (float) Place;
        Level += (aim - Level) * Math.Min(1f, Calm ? 1f : seconds * 4.2f);
        if (Level > 1.5f)
            Born = Calm ? 9f : Born + seconds;
        else
            Born = 0f;

        if (Ripple > 0f)
            Ripple += seconds * PulseSpeed;
        _beat += seconds;
        if (_beat < BeatSeconds || Place != WGMindPlace.Room)
            return false;

        Beat();
        return true;
    }

    private void Move(float to, float seconds)
    {
        _from = Eyes;
        _to = to;
        _moved = 0f;
        _moving = seconds;
    }

    /// <summary>Heavy lids: nearly half shut, a little open again, then shut.</summary>
    public static float Falling(float t)
    {
        if (t < 0.38f)
            return Ease(t / 0.38f) * 0.42f;
        if (t < 0.55f)
            return 0.42f - Ease((t - 0.38f) / 0.17f) * 0.12f;
        return 0.3f + Ease((t - 0.55f) / 0.45f) * 0.7f;
    }

    public static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
