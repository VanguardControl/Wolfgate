using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Shared._WG.Psionics.Response;
using Robust.Shared.ContentPack;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._WG.Psionics.Response;

/// <summary>Reads a server's own lines for whispers, visions and trial questions from its user data, once.</summary>
public sealed partial class WGFieldStorySystem : EntitySystem
{
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IRobustRandom _random = default!;

    private static readonly ResPath FilePath = new("/psionics-stories.json");
    private WGFieldStories _stories = new();

    internal IReadOnlyList<WGFieldRiddle> Riddles => _stories.Riddles;

    public override void Initialize()
    {
        base.Initialize();
        try
        {
            var data = _resources.UserData;
            if (!data.Exists(FilePath))
                return;

            using var stream = data.OpenRead(FilePath);
            _stories = WGFieldStories.Read(stream);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            // The parser's message can quote the file.
            Log.Warning($"Cannot read {FilePath} ({e.GetType().Name}). Using the built-in text.");
        }
    }

    internal string? Whisper() => Pick(_stories.Whispers);
    internal string? Vision() => Pick(_stories.Visions);
    internal string? Sighting() => Pick(_stories.Sightings);

    private string? Pick(string[] pool) => pool.Length == 0 ? null : pool[_random.Next(pool.Length)];
}

/// <summary>Plain text only. Reject the whole file if any entry is invalid.</summary>
internal sealed class WGFieldStories
{
    internal const int MaxBytes = 256 * 1024;
    private const int MaxEntries = 128;
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public string[] Whispers { get; init; } = Array.Empty<string>();
    public string[] Visions { get; init; } = Array.Empty<string>();
    public string[] Sightings { get; init; } = Array.Empty<string>();
    public WGFieldRiddle[] Riddles { get; init; } = Array.Empty<WGFieldRiddle>();

    internal static WGFieldStories Read(Stream stream)
    {
        if (stream.Length > MaxBytes)
            throw new InvalidDataException();

        var stories = JsonSerializer.Deserialize<WGFieldStories>(stream, Options);
        if (stories == null || !ValidLines(stories.Whispers) || !ValidLines(stories.Visions) ||
            !ValidLines(stories.Sightings) || stories.Riddles is not { Length: <= MaxEntries } ||
            stories.Riddles.Any(r => r == null || !ValidLine(r.Question) ||
                r.Answers is not { Length: 4 } || r.Correct is < 0 or >= 4 ||
                r.Answers.Any(a => !ValidLine(a, 80)) ||
                r.Answers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 4))
            throw new InvalidDataException();

        return stories;
    }

    private static bool ValidLines(string[] lines)
    {
        return lines is { Length: <= MaxEntries } && lines.All(line => ValidLine(line));
    }

    private static bool ValidLine(string line, int limit = WGFieldResponseLimits.MaxLine)
    {
        return !string.IsNullOrWhiteSpace(line) && line.Length <= limit && line.Trim() == line &&
               !line.Any(c => char.IsControl(c) || c is '[' or ']' or '\u2028' or '\u2029');
    }
}

/// <summary>The correct index belongs to the original order and never goes into the client state.</summary>
internal sealed record WGFieldRiddle(string Question, string[] Answers, [property: JsonRequired] int Correct);
