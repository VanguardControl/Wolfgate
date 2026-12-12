using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._WG.Audio.InternetSound;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.Client._WG.Audio.InternetSound;

/// <summary>
/// Puts a line in chat for each song the player starts hearing, with a link to where it comes from (#396). The link
/// runs <see cref="InternetSoundLinkCommand"/>, which opens only a link the server sent, after asking.
/// </summary>
public sealed class InternetSoundLinkSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;

    /// <summary>Links the server has sent this round, by song.</summary>
    private readonly Dictionary<int, (string Title, string Url)> _links = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<InternetSoundLinkEvent>(OnLink);
    }

    /// <summary>The link the server sent for a song, if any.</summary>
    public bool TryGetLink(int id, out string title, out string url)
    {
        title = string.Empty;
        url = string.Empty;
        if (!_links.TryGetValue(id, out var link))
            return false;

        (title, url) = link;
        return true;
    }

    /// <summary>
    /// The host of an https link, or null for anything else. Parsed by hand because the client sandbox forbids
    /// <c>UriKind</c>.
    /// </summary>
    public static string? HttpsHost(string url)
    {
        const string scheme = "https://";
        if (!url.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            return null;

        foreach (var c in url)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c))
                return null;
        }

        var authority = url.Substring(scheme.Length);
        var end = authority.IndexOfAny(new[] { '/', '?', '#' });
        if (end >= 0)
            authority = authority.Substring(0, end);

        var at = authority.LastIndexOf('@');
        if (at >= 0)
            authority = authority.Substring(at + 1);

        var colon = authority.IndexOf(':');
        var host = colon < 0 ? authority : authority.Substring(0, colon);
        return host.Length == 0 ? null : host;
    }

    private void OnLink(InternetSoundLinkEvent ev)
    {
        if (HttpsHost(ev.Url) == null)
            return;

        var first = _links.TryAdd(ev.Id, (ev.Title, ev.Url));
        if (!first)
            return;

        var title = FormattedMessage.EscapeText(ev.Title);
        var open = FormattedMessage.EscapeText(Loc.GetString("wg-internet-sound-link-open"));
        var line = Loc.GetString("wg-internet-sound-link-line", ("title", title))
                   + $" [cmdlink=\"{open}\" command=\"{InternetSoundLinkCommand.Name} {ev.Id}\"]";

        _ui.GetUIController<ChatUIController>()
            .ProcessChatMessage(new ChatMessage(ChatChannel.Server, ev.Title, line, NetEntity.Invalid, null), speechBubble: false);
    }
}
