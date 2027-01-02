using System.Linq;
using Content.Server._WG.Lattice;
using Content.Server.Chat.Systems;
using Content.Server.Radio.EntitySystems;
using Content.Shared._WG.Lattice;
using Content.Shared.GameTicking;
using Content.Shared.Paper;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.Relics;

/// <summary>The reed that speaks on any channel and keeps the voice of whoever spoke through it, and the page a name can be written on.</summary>
public sealed partial class WGRelicSystem
{
    /// <summary>What a word through the Reed costs, and how many voices it keeps.</summary>
    private const float Breath = 8f;
    private const int VoicesKept = 6;

    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;

    private readonly List<string> _voices = new();

    private void InitializeWords()
    {
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke, before: new[] { typeof(HeadsetSystem), typeof(RadioSystem) });
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        _voices.Clear();
        _been.Clear();
    }

    /// <summary>One of the voices the Reed has kept, for somebody on the roads to speak in; null if it has none.</summary>
    public string? KeptVoice() => _voices.Count == 0 ? null : _random.Pick(_voices);

    /// <summary>Speaking to a channel with the Reed in hand gets through any jamming.</summary>
    private void OnSpoke(EntitySpokeEvent args)
    {
        if (args.Channel is not { } channel || Held(args.Source, WGRelicKind.Reed) is not { } reed)
            return;

        _audio.PlayPvs(reed.Comp.Sound, reed);
        _radio.SendRadioMessage(args.Source, args.Message, channel, reed, language: args.Language, jammable: false);
        // Their headset would say it a second time.
        args.Channel = null;
        _drift.Add(args.Source, Breath, WGDriftFlavour.Unmooring);
        var voice = Name(args.Source);
        _voices.Remove(voice);
        _voices.Add(voice);
        if (_voices.Count > VoicesKept)
            _voices.RemoveAt(0);
    }

    /// <summary>Whether the page that was torn out has somebody's name on it.</summary>
    public bool TornOut(string name) => Pages().Exists(line => string.Equals(line, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The names on the pages that were torn out, wherever they are: the first line of each, and only that.</summary>
    public List<string> Pages()
    {
        var names = new List<string>();
        var pages = AllEntityQuery<WGRelicComponent, PaperComponent>();
        while (pages.MoveNext(out _, out var relic, out var paper))
        {
            if (relic.Kind == WGRelicKind.Page && paper.Content.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) is { } line)
                names.Add(line);
        }

        return names;
    }
}
