using Content.Server.Chat.Systems;
using Content.Shared._EinsteinEngines.Language.Systems;

namespace Content.Server._WG.Cathedral;

/// <summary>What the Shard can say again of what it hears.</summary>
public static class WGCathedralSpeech
{
    /// <summary>Whether something was said in a language everybody has. Anything else would be given away by being said again.</summary>
    public static bool InCommon(this EntitySpokeEvent args)
    {
        return args.Language.ID == SharedLanguageSystem.FallbackLanguagePrototype || args.Language.ID == SharedLanguageSystem.UniversalPrototype;
    }

    /// <summary>Whether it was made with the voice. What is signed is only seen.</summary>
    public static bool IsVoiced(this EntitySpokeEvent args)
    {
        return args.Language.SpeechOverride.RequireSpeech;
    }
}
