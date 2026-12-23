using Content.Server._WG.ChatPortraits;
using Content.Shared.Chat;
using Robust.Shared.Player;

namespace Content.Server.Chat.Systems;

// Headshots beside spoken lines; see Content.Server/_WG/ChatPortraits.
public sealed partial class ChatSystem
{
    [Dependency] private WGChatPortraitSystem _wgPortraits = default!;

    /// <summary>Whether a voice is heard as the speaker's own: no voice mask or the like, and their name in what is shown.</summary>
    private bool WgOwnVoice(EntityUid source, TransformSpeakerNameEvent heard)
    {
        return !heard.WgDisguised && heard.VoiceName.Contains(Name(source), StringComparison.Ordinal);
    }

    /// <summary>
    /// The headshot to send one listener with a line said under the speaker's own name, or null. A listener who sees the
    /// speech bubble on a vehicle's hull doesn't see who is inside.
    /// </summary>
    private string? WgPortrait(EntityUid source, EntityUid listener, ICommonSession session, ICChatRecipientData data)
    {
        return data.BubbleSource == null ? _wgPortraits.Show(source, listener, session) : null;
    }
}
