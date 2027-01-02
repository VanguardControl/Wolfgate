using System.Linq;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Body.Components;
using Content.Server.Chat.Systems;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Echo;

/// <summary>
/// Echo of the Dead: what was said round somebody as they went down and as they died stays where they died, for the rest of
/// the round, and a psion there can hear it again. It knows which voice was the dead one's. It has no names to give.
/// </summary>
public sealed partial class WGPsionicLastWordsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private LanguageSystem _languages = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicChatHooks _chat = default!;
    [Dependency] private WGPsionicUndertowSystem _undertow = default!;

    public const string MarkProto = "WGPsionicLastWordsMark";

    /// <summary>How near, in tiles, something has to be said for the place to keep it.</summary>
    private const float Near = 10f;
    private const float NearWhisper = 3f;

    /// <summary>A psion who walks further than this from the place stops hearing it.</summary>
    private const float Leash = 5f;

    private const int MostLines = 6;

    /// <summary>Of those, how many may come from the moment they went down, if there was more to hear later.</summary>
    private const int MostFromTheFall = 4;
    private const int MostMarks = 64;

    private static readonly TimeSpan Memory = TimeSpan.FromSeconds(60);

    /// <summary>How long anything said is kept at all. A mind has it for longer than a place.</summary>
    private static readonly TimeSpan Kept = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(1.8);

    private readonly Queue<WGPsionicSaid> _said = new();
    private readonly Dictionary<EntityUid, List<WGPsionicSaid>> _fell = new();
    private readonly List<EntityUid> _marks = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<MindContainerComponent, BeforeGibbedEvent>(OnGibbed);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _said.Clear();
            _fell.Clear();
            _marks.Clear();
        });
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        // Hands make no sound for a place to keep.
        if (!args.Language.SpeechOverride.RequireSpeech || Transform(args.Source).MapID == MapId.Nullspace)
            return;

        var now = _timing.CurTime;
        while (_said.TryPeek(out var old) && now - old.At > Kept)
        {
            _said.Dequeue();
        }

        _said.Enqueue(new WGPsionicSaid(now, args.Source, _transform.GetMoverCoordinates(args.Source), args.Message, args.IsWhisper, args.Language.ID));
    }

    private void OnMobState(MobStateChangedEvent args)
    {
        switch (args.NewMobState)
        {
            case MobState.Critical when args.OldMobState == MobState.Alive && HasPlayer(args.Target):
                _fell[args.Target] = Heard(args.Target);
                break;
            case MobState.Alive:
                _fell.Remove(args.Target);
                break;
            case MobState.Dead when args.OldMobState != MobState.Dead && HasPlayer(args.Target):
                Leave(args.Target);
                break;
        }
    }

    private void OnGibbed(Entity<MindContainerComponent> ent, ref BeforeGibbedEvent args)
    {
        if (!_bodies.IsDead(ent) && HasPlayer(ent))
            Leave(ent);
    }

    /// <summary>Somebody a player has been, here or gone. The rest of what dies in a round has nothing to say.</summary>
    private bool HasPlayer(EntityUid body)
    {
        return HasComp<WGPsionicCharacterComponent>(body)
            || _minds.TryGetMind(body, out _, out var mind) && (mind.UserId ?? mind.OriginalOwnerUserId) != null;
    }

    private List<WGPsionicSaid> Heard(EntityUid body)
    {
        return HeardBy(body, Memory);
    }

    /// <summary>What was said near a body of late, oldest first. Three minutes back at the most.</summary>
    public List<WGPsionicSaid> HeardBy(EntityUid body, TimeSpan back)
    {
        var here = _transform.GetMoverCoordinates(body);
        var since = _timing.CurTime - back;
        return _said.Where(said => said.At >= since
            && said.Where.IsValid(EntityManager)
            && _transform.InRange(said.Where, here, said.Whisper ? NearWhisper : Near)).ToList();
    }

    /// <summary>Leaves an echo where a body is now. Null if it is nowhere.</summary>
    public EntityUid? Leave(EntityUid body)
    {
        _fell.Remove(body, out var fell);
        var at = _transform.GetMoverCoordinates(body);
        if (Transform(body).MapID == MapId.Nullspace || !at.IsValid(EntityManager))
            return null;

        _marks.RemoveAll(mark => TerminatingOrDeleted(mark));
        if (_marks.Count >= MostMarks)
        {
            QueueDel(_marks[0]);
            _marks.RemoveAt(0);
        }

        var mark = SpawnAttachedTo(MarkProto, at);
        var echo = EnsureComp<WGPsionicLastWordsComponent>(mark);
        echo.Who = body;
        echo.Died = _timing.CurTime;
        echo.Lines = Choose(body, fell ?? new List<WGPsionicSaid>(), Heard(body));
        _undertow.SetInUndertow(mark, true);
        _marks.Add(mark);
        return mark;
    }

    /// <summary>The last things said as somebody went down and as they died, in order, their own last words always among them.</summary>
    public static List<WGPsionicSaid> Choose(EntityUid body, List<WGPsionicSaid> fell, List<WGPsionicSaid> died)
    {
        var kept = new HashSet<WGPsionicSaid>();
        var all = fell.Union(died).OrderBy(said => said.At).ToList();
        if (all.LastOrDefault(said => said.Speaker == body) is { } own)
            kept.Add(own);

        Keep(fell, died.Except(fell).Any() ? MostFromTheFall : MostLines);
        Keep(all, MostLines);
        return all.Where(kept.Contains).ToList();

        void Keep(List<WGPsionicSaid> from, int most)
        {
            for (var i = from.Count - 1; i >= 0 && kept.Count < most; i--)
            {
                kept.Add(from[i]);
            }
        }
    }

    /// <summary>The echo nearest a spot, if there is one within reach.</summary>
    public Entity<WGPsionicLastWordsComponent>? Nearest(EntityCoordinates spot, float reach)
    {
        Entity<WGPsionicLastWordsComponent>? nearest = null;
        var best = reach;
        var query = EntityQueryEnumerator<WGPsionicLastWordsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var echo, out var xform))
        {
            if (!spot.TryDistance(EntityManager, _transform, xform.Coordinates, out var distance) || distance > best)
                continue;

            best = distance;
            nearest = (uid, echo);
        }

        return nearest;
    }

    /// <summary>Lets a psion hear the echo nearest a spot, a line at a time. False if nobody died there.</summary>
    public bool Listen(EntityUid psion, EntityCoordinates spot, float reach)
    {
        if (Nearest(spot, reach) is not { } echo)
            return false;

        var listening = EnsureComp<WGPsionicListeningBackComponent>(psion);
        listening.Mark = echo;
        listening.Next = _timing.CurTime;
        listening.Lines = new Queue<string>(Lines(psion, echo.Comp));
        return true;
    }

    /// <summary>What one psion hears of an echo: how long ago it was, then every line, as their own ears would have it.</summary>
    public List<string> Lines(EntityUid psion, WGPsionicLastWordsComponent echo)
    {
        var lines = new List<string>
        {
            Loc.GetString("wg-psionics-last-words-when", ("minutes", (int) (_timing.CurTime - echo.Died).TotalMinutes)),
        };

        var voices = new List<EntityUid>();
        foreach (var said in echo.Lines)
        {
            var words = said.Words;
            if (!_languages.CanUnderstand(psion, said.Language) && _proto.TryIndex(said.Language, out var language))
                words = _languages.ObfuscateSpeech(words, language);

            if (said.Speaker == echo.Who)
            {
                lines.Add(Loc.GetString("wg-psionics-last-words-own", ("words", words), ("whisper", said.Whisper)));
                continue;
            }

            if (!voices.Contains(said.Speaker))
                voices.Add(said.Speaker);

            lines.Add(Loc.GetString("wg-psionics-last-words-voice", ("voice", voices.IndexOf(said.Speaker) + 1), ("words", words), ("whisper", said.Whisper)));
        }

        lines.Add(Loc.GetString(echo.Lines.Count > 0 ? "wg-psionics-last-words-over" : "wg-psionics-last-words-silence"));
        return lines;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGPsionicListeningBackComponent>();
        while (query.MoveNext(out var uid, out var listening))
        {
            if (now < listening.Next)
                continue;

            listening.Next = now + Pause;
            if (TerminatingOrDeleted(listening.Mark) || !_transform.InRange(uid, listening.Mark, Leash) || _bodies.CannotAct(uid))
            {
                _popup.PopupEntity(Loc.GetString("wg-psionics-last-words-lost"), uid, uid);
                RemCompDeferred<WGPsionicListeningBackComponent>(uid);
                continue;
            }

            if (listening.Lines.TryDequeue(out var line))
            {
                var colour = CompOrNull<WGPsionComponent>(uid)?.Colour ?? WGPsionics.FieldBlue;
                _chat.PrivateOver(uid, listening.Mark, line, colour);
            }

            if (listening.Lines.Count == 0)
                RemCompDeferred<WGPsionicListeningBackComponent>(uid);
        }
    }
}

/// <summary>One thing somebody said out loud, and where.</summary>
public sealed record WGPsionicSaid(
    TimeSpan At,
    EntityUid Speaker,
    EntityCoordinates Where,
    string Words,
    bool Whisper,
    ProtoId<LanguagePrototype> Language);

/// <summary>What was said round somebody who died here.</summary>
[RegisterComponent]
[Access(typeof(WGPsionicLastWordsSystem))]
public sealed partial class WGPsionicLastWordsComponent : Component
{
    [ViewVariables]
    public EntityUid Who;

    [ViewVariables]
    public TimeSpan Died;

    [ViewVariables]
    public List<WGPsionicSaid> Lines = new();
}

/// <summary>A psion hearing an echo, a line at a time.</summary>
[RegisterComponent]
[Access(typeof(WGPsionicLastWordsSystem))]
public sealed partial class WGPsionicListeningBackComponent : Component
{
    [ViewVariables]
    public EntityUid Mark;

    [ViewVariables]
    public TimeSpan Next;

    [ViewVariables]
    public Queue<string> Lines = new();
}
