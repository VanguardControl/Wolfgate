using System.Linq;
using Content.Server.Chat.Systems;
using Content.Server.Speech;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>What a player meant to say before their accent got hold of it. A right answer is right with a lisp as well.</summary>
public sealed partial class WGPlainWordsSystem : EntitySystem
{
    /// <summary>The share of the letters that has to come out, in their order, for anybody to know what was meant. Through a gag none of it does.</summary>
    private const float Enough = 0.7f;

    /// <summary>Letters that are looked at. Nothing anybody has to say here is as long as that.</summary>
    private const int Most = 160;

    [Dependency] private IGameTiming _timing = default!;

    /// <summary>What each player wanted to say in this tick. The things in quotes in an emote come one by one, and are heard as one.</summary>
    private readonly Dictionary<EntityUid, List<string>> _meant = new();
    private GameTick _tick;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TransformSpeechEvent>(OnTransform, before: new[] { typeof(AccentSystem) });
    }

    private void OnTransform(TransformSpeechEvent args)
    {
        if (!HasComp<ActorComponent>(args.Sender))
            return;

        if (_tick != _timing.CurTick)
            _meant.Clear();

        _tick = _timing.CurTick;
        _meant.GetOrNew(args.Sender).Add(args.Message);
    }

    /// <summary>What somebody wanted to say, if that can be made out of what came out, and otherwise only that.</summary>
    public string Meant(EntitySpokeEvent args)
    {
        if (_tick != _timing.CurTick || !_meant.TryGetValue(args.Source, out var parts))
            return args.Message;

        var meant = string.Join(' ', parts);
        if (meant == args.Message || CanBeMadeOut(meant, args.Message))
            return meant;

        return CanBeMadeOut(parts[^1], args.Message) ? parts[^1] : args.Message;
    }

    /// <summary>Whether what somebody typed begins with one of these words, whatever comes after it.</summary>
    public static bool BeginsWith(string typed, string words)
    {
        typed = typed.TrimStart();
        var end = 0;
        while (end < typed.Length && char.IsLetter(typed[end]))
        {
            end++;
        }

        return end > 0 && words.Split(' ').Contains(typed[..end]);
    }

    /// <summary>Whether enough of the letters somebody meant are in what was heard, in the order they belong in.</summary>
    public static bool CanBeMadeOut(string meant, string heard)
    {
        var want = Letters(meant);
        var got = Letters(heard);
        if (want.Count == 0)
            return false;

        // The longest run of letters the two have in common, whatever is between them.
        var row = new int[got.Count + 1];
        foreach (var letter in want)
        {
            var corner = 0;
            for (var i = 1; i < row.Length; i++)
            {
                var above = row[i];
                row[i] = letter == got[i - 1] ? corner + 1 : Math.Max(above, row[i - 1]);
                corner = above;
            }
        }

        return row[^1] >= want.Count * Enough;
    }

    private static List<char> Letters(string text)
    {
        var letters = new List<char>();
        foreach (var letter in text)
        {
            if (letters.Count == Most)
                break;

            if (char.IsLetterOrDigit(letter))
                letters.Add(char.ToLowerInvariant(letter));
        }

        return letters;
    }
}
