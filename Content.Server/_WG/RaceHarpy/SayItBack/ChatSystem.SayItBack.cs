using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <summary>
    /// Says words again that someone else said, under the name of whoever repeats them and in the language they were said
    /// in. No accent touches them, and it isn't speech: no microphone, recorder or radio picks it up, so a line can't be
    /// sent on or go round in circles. <paramref name="first"/> is who said it first, for the admin log only.
    /// </summary>
    public void WgSayBack(EntityUid source, string words, LanguagePrototype language, string first)
    {
        var heard = new TransformSpeakerNameEvent(source, Name(source));
        RaiseLocalEvent(source, heard);
        var name = FormattedMessage.EscapeText(heard.VoiceName);
        var scrambled = _language.ObfuscateSpeech(words, language);
        var verb = Loc.GetString("wg-harpy-say-back-verb");

        if (TryComp<ActorComponent>(source, out var actor))
            _chatManager.EnsurePlayer(actor.PlayerSession.UserId)?.AddEntity(GetNetEntity(source));

        using var plain = WgNoStyle(source);
        // It takes the place of "says", in every wrap below.
        _wgSpeechAction = (source, $"[italic]{verb}[/italic]");
        try
        {
            var clear = WrapPublicMessage(source, name, WgSafeSpeech(words), language);
            var foreign = WrapPublicMessage(source, name, WgSafeSpeech(scrambled), language, obfuscated: true);
            foreach (var (session, data) in GetRecipients(source, VoiceRange))
            {
                var range = MessageRangeCheck(session, data, ChatTransmitRange.Normal);
                if (range == MessageRangeCheckResult.Disallowed || session.AttachedEntity is not { Valid: true } listener)
                    continue;

                var (text, wrapped) = _language.CanUnderstand(listener, language.ID) ? (words, clear) : (scrambled, foreign);
                if (WgCantHear(listener, source, language))
                    (text, wrapped) = WgDeafHeard(source, name, text, language, null);

                _chatManager.ChatMessageToOne(ChatChannel.Local, text, wrapped, data.BubbleSource ?? source,
                    range == MessageRangeCheckResult.HideChat, session.Channel);
            }

            _replay.RecordServerMessage(new ChatMessage(ChatChannel.Local, words, clear, GetNetEntity(source), null));
        }
        finally
        {
            WgEndSpeechAction();
        }

        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"{ToPrettyString(source):user} said back what {first} said: {words}");
    }
}