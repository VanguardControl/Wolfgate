using Content.Server._WG.Psionics.Hush;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Shared.Player;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <summary>
    /// Says a psion's words where they threw their voice, in their own accent. False if it isn't thrown, or if the words
    /// aren't said with a voice, so they come out as usual.
    /// </summary>
    private bool WgSayThrown(EntityUid source, string message, ChatTransmitRange range, LanguagePrototype language,
        bool hideLog, bool ignoreActionBlocker)
    {
        if (!language.SpeechOverride.RequireSpeech
            || !EntityManager.System<WGPsionicVoiceSystem>().TryGetVoice(source, out var thrown))
            return false;

        // Whatever takes their voice takes it there as well, and so does a silence round the spot.
        var voice = thrown.Value;
        if (!ignoreActionBlocker && !_actionBlocker.CanSpeak(source) || !_actionBlocker.CanSpeak(voice))
            return WgRefuseSpeech(source);

        if (TryComp<ActorComponent>(source, out var actor))
            _chatManager.EnsurePlayer(actor.PlayerSession.UserId).AddEntity(GetNetEntity(voice));

        using var typed = WgHoldStyle(voice, WgStyleFor(source, message));
        var words = TransformSpeech(source, message, language);
        if (WgSpeechMuffledByVacuum(voice, language))
            SendEntityWhisper(voice, words, range, null, null, language, true);
        else
            SendEntitySpeak(voice, words, range, null, language, true);

        if (!hideLog)
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Say from {ToPrettyString(source):user}, thrown to {Transform(voice).Coordinates}: {message}");

        return true;
    }
}
