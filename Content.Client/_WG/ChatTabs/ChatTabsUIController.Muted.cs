using Content.Shared._WG.ChatTabs;
using Content.Shared.Chat;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatTabs;

// Automated radio speakers the player has muted. The lines stay in the history, so an unmuted speaker's come back.
public sealed partial class ChatTabsUIController
{
    /// <summary>The most speakers a player can mute.</summary>
    public const int MaxMutedSpeakers = 50;

    private readonly List<string> _muted = new();

    /// <summary>The names of the muted speakers, in the order they were muted.</summary>
    public IReadOnlyList<string> MutedSpeakers => _muted;

    /// <summary><see cref="MutedSpeakers"/> changed.</summary>
    public event Action? MutedChanged;

    private void InitializeMuted()
    {
        foreach (var name in _cfg.GetCVar(WGChatTabsCVars.MutedSpeakers).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (_muted.Count < MaxMutedSpeakers && !_muted.Contains(name))
                _muted.Add(name);
        }
    }

    /// <summary>Whether a line is from a muted speaker. Only a line the server marks as automated can be.</summary>
    public bool IsMuted(ChatMessage msg)
    {
        return msg.WgAnnouncer is { } name && _muted.Contains(name);
    }

    /// <summary>Hides an automated speaker's radio lines on every tab.</summary>
    public void Mute(string name)
    {
        if (name.Length == 0 || name.Contains('\n') || _muted.Count >= MaxMutedSpeakers || _muted.Contains(name))
            return;

        _muted.Add(name);
        SaveMuted();
    }

    public void Unmute(string name)
    {
        if (_muted.Remove(name))
            SaveMuted();
    }

    /// <summary>Puts a mute button at the end of an automated speaker's line.</summary>
    public void AddMuteLink(ChatMessage msg)
    {
        // A line played back from a replay has the button already.
        if (msg.WgAnnouncer is not { Length: > 0 } name || msg.WrappedMessage.Contains($"[{WGMuteSpeakerTag.TagName}="))
            return;

        msg.WrappedMessage = $"{msg.WrappedMessage} [{WGMuteSpeakerTag.TagName}=\"{FormattedMessage.EscapeStringParameter(name)}\"/]";
    }

    private void SaveMuted()
    {
        _cfg.SetCVar(WGChatTabsCVars.MutedSpeakers, string.Join('\n', _muted));
        _cfg.SaveToFile();
        MutedChanged?.Invoke();
        OnFilterChanged();
    }
}
