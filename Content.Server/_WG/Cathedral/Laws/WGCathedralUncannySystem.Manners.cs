using Content.Server._WG.Cathedral.People;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>Raised broadcast when somebody types an emote that has no sound of its own. Text is lower case, with nothing round it.</summary>
[ByRefEvent]
public readonly record struct WGTypedEmoteEvent(EntityUid Who, string Text);

/// <summary>What a visitor does is done back: they laugh with whoever laughs, wave to whoever waves, and stand by whoever weeps.</summary>
public sealed partial class WGCathedralUncannySystem
{
    /// <summary>How many kinds of greeting there are in <c>laws.ftl</c>.</summary>
    private const int Greetings = 3;

    /// <summary>How many do it back, and tiles to whoever is near enough to lay a hand on a shoulder.</summary>
    private const int Answerers = 4;
    private const float Reach = 6f;

    private static readonly ProtoId<EmotePrototype> Laughs = "Laugh", Weeps = "Crying";
    private static readonly HashSet<ProtoId<EmotePrototype>> Given = new() { Laughs, "Salute", "Clap", "ClapSingle", "Snap" };

    /// <summary>How long they take over it, how much longer the next of them does, and how long they stand by somebody who weeps.</summary>
    private static readonly TimeSpan Later = TimeSpan.FromSeconds(0.9), Apart = TimeSpan.FromSeconds(0.12), Stand = TimeSpan.FromSeconds(7);

    [Dependency] private RotateToFaceSystem _face = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private readonly List<(TimeSpan When, EntityUid Who, EntityUid To, ProtoId<EmotePrototype>? Emote, string Text)> _back = new();

    private void InitializeManners()
    {
        SubscribeLocalEvent<WGTypedEmoteEvent>(OnTyped);
    }

    private void UpdateManners()
    {
        var now = _timing.CurTime;
        for (var i = _back.Count - 1; i >= 0; i--)
        {
            var (when, who, to, emote, text) = _back[i];
            if (now < when)
                continue;

            _back.RemoveAt(i);
            if (TerminatingOrDeleted(who) || TerminatingOrDeleted(to) || !_mobs.IsAlive(who))
                continue;

            if (emote is { } done)
                _chat.TryEmoteWithChat(who, done, ChatTransmitRange.GhostRangeLimit, hideLog: true, ignoreActionBlocker: true, forceEmote: true);
            else if (text.Length > 0)
                _chat.TrySendInGameICMessage(who, text, InGameICChatType.Emote, ChatTransmitRange.GhostRangeLimit, hideLog: true, ignoreActionBlocker: true);
            else if ((_transform.GetWorldPosition(who) - _transform.GetWorldPosition(to)).Length() <= Reach)
                _popup.PopupEntity(Loc.GetString("wg-cathedral-manners-comfort"), to, to);
        }
    }

    /// <summary>Has those near a visitor give back what the visitor has just done.</summary>
    public void GiveBack(EntityUid mob, ProtoId<EmotePrototype> emote)
    {
        if (emote == Weeps)
            StandBy(mob);
        else if (Given.Contains(emote))
            Answer(mob, emote, string.Empty);
    }

    private void OnTyped(ref WGTypedEmoteEvent args)
    {
        if (!CanSpend(args.Who))
            return;

        for (var kind = 1; kind <= Greetings; kind++)
        {
            if (!WGPlainWordsSystem.BeginsWith(args.Text, Loc.GetString($"wg-cathedral-manners-{kind}-words")))
                continue;

            Answer(args.Who, null, Loc.GetString($"wg-cathedral-manners-{kind}"));
            return;
        }
    }

    private void Answer(EntityUid mob, ProtoId<EmotePrototype>? emote, string text)
    {
        if (_stroke.Held || !CanSpend(mob))
            return;

        var near = Near(mob, Earshot, Answerers);
        if (near.Count == 0)
            return;

        Spend(mob);
        for (var i = 0; i < near.Count; i++)
        {
            _back.Add((_timing.CurTime + Later + Apart * i, near[i], mob, emote, text));
        }
    }

    /// <summary>Everybody within hearing of somebody who weeps stands still until it is done, and the nearest has a hand for their shoulder.</summary>
    private void StandBy(EntityUid mob)
    {
        if (!CanSpend(mob))
            return;

        var near = Near(mob, Earshot, Voices);
        if (near.Count == 0)
            return;

        Spend(mob);
        foreach (var who in near)
        {
            if (!TryComp<WGTimetableWalkerComponent>(who, out var walker) || walker.Squad >= 0)
                continue;

            _table.Lose((who, walker));
            _face.TryFaceCoordinates(who, _transform.GetWorldPosition(mob));
        }

        _back.Add((_timing.CurTime + Stand, near[0], mob, null, string.Empty));
    }
}
