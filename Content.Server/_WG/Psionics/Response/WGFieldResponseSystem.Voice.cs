using System.Text;
using Content.Server._WG.Announcements;
using Content.Shared._WG.Announcements;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Response;
using Content.Shared.Database;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.Psionics.Response;

/// <summary>Announcements and global sensory effects for event staff.</summary>
public sealed partial class WGFieldResponseSystem
{
    [Dependency] private WGAnnounceSystem _announce = default!;
    [Dependency] private ISharedPlayerManager _players = default!;

    private const int CodeSize = 18;
    private const int CodeTitleSize = 22;

    /// <summary>Duration of each global effect, in seconds.</summary>
    private static readonly float[] PresenceSeconds = { 4f, 7f, 10f };

    /// <summary>Each announcement briefly lowers the volume.</summary>
    private const float AnnounceHushSeconds = 3f;

    /// <summary>
    /// Broadcasts through the Announcements module. In silence code only psions are given the
    /// words; sealed, nobody is. Returns the Fluent id of what was wrong, or null once it is out.
    /// </summary>
    public string? Announce(WGFieldResponseVoiceMode mode, string sender, string title, string body, bool chip, string by)
    {
        sender = Clean(sender, WGFieldResponseLimits.MaxSender, false);
        title = Clean(title, WGFieldResponseLimits.MaxTitle, false);
        body = Clean(body, WGFieldResponseLimits.MaxBody, true);
        if (body.Length == 0)
            return "wg-response-announce-empty";

        if (sender.Length == 0)
            sender = Loc.GetString("wg-response-announce-sender");

        var everyone = Filter.Broadcast();
        string? error;
        if (mode == WGFieldResponseVoiceMode.Words)
        {
            error = _announce.Send(Request(sender, title, body, false, chip, body), everyone, by);
        }
        else
        {
            int? seal = mode == WGFieldResponseVoiceMode.Sealed ? _random.Next() : null;
            var shapes = Shapes(title, body, seal, false);
            var coded = Loc.GetString("wg-response-announce-chip-coded");
            if (mode == WGFieldResponseVoiceMode.Sealed)
            {
                error = _announce.Send(Request(sender, string.Empty, shapes, true, chip, coded), everyone, by);
            }
            else
            {
                var psions = Filter.Empty().AddWhere(IsPsion, _players);
                var others = Filter.Empty().AddWhere(session => !IsPsion(session), _players);
                error = others.Count == 0
                    ? null
                    : _announce.Send(Request(sender, string.Empty, shapes, true, chip, coded), others, by);
                if (error == null && psions.Count > 0)
                    error = _announce.Send(Request(sender, string.Empty, Shapes(title, body, null, true), true, chip, coded), psions, by);
            }
        }

        if (error != null)
            return error;

        RaiseNetworkEvent(new WGFieldResponsePresenceEvent(WGFieldResponsePresence.Doubt, null, AnnounceHushSeconds), Filter.Empty().AddWhere(InGame, _players));
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} announced ({mode}) as {sender}: {title} {body}");
        return null;
    }

    /// <summary>
    /// Triggers a global effect: the sound drops away, the edges of the view cool, and one line arrives if
    /// there is one. It does nothing else to anyone.
    /// </summary>
    public void Presence(WGFieldResponsePresence strength, string? line, string by)
    {
        line = string.IsNullOrWhiteSpace(line) ? null : Clean(line, WGFieldResponseLimits.MaxLine, false);
        var seconds = PresenceSeconds[Math.Clamp((int) strength, 0, PresenceSeconds.Length - 1)];
        var filter = Filter.Empty().AddWhere(InGame, _players);
        RaiseNetworkEvent(new WGFieldResponsePresenceEvent(strength, line, seconds), filter);
        if (line != null)
        {
            var markup = Loc.GetString("wg-response-voice-presence", ("line", _chatHooks.Escape(line)));
            foreach (var session in filter.Recipients)
            {
                if (session.AttachedEntity is { } uid)
                    _chatHooks.Private(uid, markup);
            }
        }

        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} triggered a global response ({strength}): {line ?? "no line"}");
    }

    private bool IsPsion(ICommonSession session)
    {
        return session.AttachedEntity is { } uid && HasComp<WGPsionComponent>(uid);
    }

    private static bool InGame(ICommonSession session)
    {
        return session.AttachedEntity != null;
    }

    /// <summary>A title and a body as silence code, with the words beneath each for those who are given them.</summary>
    private string Shapes(string title, string body, int? seal, bool withWords)
    {
        var builder = new StringBuilder();
        if (title.Length > 0)
        {
            builder.Append(WGSilenceCode.Markup(WGSilenceCode.Encode(title, seal), WGPsionics.FieldBlue, CodeTitleSize));
            builder.Append('\n');
            if (withWords)
            {
                builder.Append(Loc.GetString("wg-response-announce-words", ("words", FormattedMessage.EscapeText(title))));
                builder.Append('\n');
            }
        }

        builder.Append(WGSilenceCode.Markup(WGSilenceCode.Encode(body, seal), WGPsionics.FieldBlue, CodeSize));
        if (withWords)
        {
            builder.Append('\n');
            builder.Append(Loc.GetString("wg-response-announce-words", ("words", FormattedMessage.EscapeText(body))));
        }

        return builder.ToString();
    }

    private static WGAnnounceRequest Request(string sender, string title, string body, bool markup, bool chip, string chipText)
    {
        var chipTitle = sender.Length > WGAnnounceLimits.MaxChipTitle ? sender[..WGAnnounceLimits.MaxChipTitle] : sender;
        chipText = chipText.ReplaceLineEndings(" ");
        if (chipText.Length > WGAnnounceLimits.MaxChipText)
            chipText = chipText[..WGAnnounceLimits.MaxChipText];

        return new WGAnnounceRequest
        {
            Sender = sender,
            Title = title,
            Body = body,
            AllowMarkup = markup,
            Accent = WGPsionics.FieldBlue,
            Target = WGAnnounceTarget.Everyone,
            PostToChat = true,
            SoundMode = WGAnnounceSoundMode.None,
            ShowChip = chip,
            ChipLevel = WGAnnounceChipLevel.Custom,
            ChipTitle = chipTitle,
            ChipText = chipText,
            ChipDuration = 12f,
        };
    }

    /// <summary>A storyteller's words made safe to send: trimmed, capped, no control characters.</summary>
    private static string Clean(string? text, int max, bool lines)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var builder = new StringBuilder(Math.Min(text.Length, max));
        foreach (var c in text.Trim())
        {
            if (builder.Length >= max)
                break;

            if (c == '\n' && lines)
                builder.Append('\n');
            else if (!char.IsControl(c))
                builder.Append(c);
        }

        return builder.ToString();
    }
}
