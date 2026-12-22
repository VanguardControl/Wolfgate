using Robust.Shared.Serialization;

namespace Content.Shared._WG.ActionLayouts;

/// <summary>Server to client: every action bar order the player has saved, sent once after they join.</summary>
[Serializable, NetSerializable]
public sealed class WGActionLayoutStateEvent : EntityEventArgs
{
    /// <summary>Layout key to action prototype IDs in order.</summary>
    public Dictionary<string, List<string>> Layouts = new();
}

/// <summary>
/// Client to server: save this order as mine. The server takes the player from the connection, so the message can't
/// name one.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGActionLayoutSaveEvent : EntityEventArgs
{
    public string Key = string.Empty;

    /// <summary>Action prototype IDs in order. Empty forgets the saved order.</summary>
    public List<string> Actions = new();
}
