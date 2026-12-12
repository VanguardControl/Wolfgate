using Robust.Shared.Serialization;

namespace Content.Shared._WG.Audio.InternetSound;

/// <summary>
/// Tells a listener where the song they are hearing comes from, so they can open it (#396). Not sent for stealth plays.
/// </summary>
[Serializable, NetSerializable]
public sealed class InternetSoundLinkEvent(int id, string title, string url) : EntityEventArgs
{
    public readonly int Id = id;
    public readonly string Title = title;
    public readonly string Url = url;
}
