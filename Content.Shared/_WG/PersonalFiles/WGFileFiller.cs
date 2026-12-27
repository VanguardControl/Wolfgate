using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>Fills the empty prompts of a file with suggestions that fit the character, and remembers which ones it filled.</summary>
public sealed class WGFileFiller
{
    /// <summary>What it put in, by prompt. An answer the player changed since is theirs.</summary>
    private readonly Dictionary<ProtoId<WGFilePromptPrototype>, string> _filled = new();

    /// <summary>Forgets what it filled, for another file.</summary>
    public void Clear()
    {
        _filled.Clear();
    }

    /// <summary>
    /// Puts a suggestion in each prompt that is empty, and another one in each that still holds what this put there. Returns whether
    /// anything changed. A prompt that fills itself with the character's languages is left alone.
    /// </summary>
    public bool Fill(WGPersonalFileData file, IEnumerable<WGFilePromptPrototype> prompts, WGFileBackground background, IRobustRandom random)
    {
        var changed = false;
        foreach (var prompt in prompts)
        {
            if (prompt.Languages)
                continue;

            var id = new ProtoId<WGFilePromptPrototype>(prompt.ID);
            var now = file.Answers.GetValueOrDefault(id);
            if (now != null && _filled.GetValueOrDefault(id) != now)
                continue;

            var suggestions = prompt.SuggestionsFor(background);
            if (now != null)
                suggestions.Remove(now);

            if (suggestions.Count == 0)
                continue;

            var picked = random.Pick(suggestions);
            _filled[id] = picked;
            file.Answers[id] = picked;
            changed = true;
        }

        return changed;
    }
}
