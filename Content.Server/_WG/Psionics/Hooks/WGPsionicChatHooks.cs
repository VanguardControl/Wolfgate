using Content.Server.Chat.Managers;
using Content.Shared._WG.ChatFormatting;
using Content.Shared.Chat;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.Psionics.Hooks;

/// <summary>Seam: everything psionics says through the game's chat.</summary>
public sealed partial class WGPsionicChatHooks : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;

    /// <summary>The chat's dark background, and how far a colour has to stand out from it to be read.</summary>
    private const int Background = 0x2B2B2B;
    private const float Contrast = 3f;

    /// <summary>
    /// A line only one player sees, in their chat. The markup is trusted: anything a player typed must go through
    /// <see cref="Escape"/> first.
    /// </summary>
    public bool Private(EntityUid to, string markup)
    {
        if (!TryComp<ActorComponent>(to, out var actor))
            return false;

        var plain = FormattedMessage.RemoveMarkupPermissive(markup);
        _chat.ChatMessageToOne(ChatChannel.Emotes, plain, markup, EntityUid.Invalid, false, actor.PlayerSession.Channel, recordReplay: false);
        return true;
    }

    /// <summary>Tells one player something in chat and over an entity they can see. The popup doesn't write it to chat again.</summary>
    public void PrivateOver(EntityUid to, EntityUid over, string words, Color colour, PopupType type = PopupType.Medium)
    {
        if (Private(to, $"[color={colour.ToHex()}][italic]{Escape(words)}[/italic][/color]"))
            RaiseNetworkEvent(new PopupEntityEvent(words, type, GetNetEntity(over)) { WgInChat = true }, to);
    }

    /// <summary>
    /// A popup for one player in a colour of its own, over an entity they can see. Their chat keeps it in the same
    /// colour. One too dark to read is turned up in its own hue.
    /// </summary>
    public void Over(EntityUid to, EntityUid over, string words, Color colour, PopupType type = PopupType.Medium)
    {
        var read = WGChatStyle.Unpack(WGChatContrast.Brighten(WGChatStyle.Pack(colour), Background, Contrast));
        RaiseNetworkEvent(new PopupEntityEvent(words, type, GetNetEntity(over)) { WgColor = read }, to);
    }

    /// <summary>Makes a player's words safe to put inside markup.</summary>
    public string Escape(string text)
    {
        return FormattedMessage.EscapeText(text);
    }
}
