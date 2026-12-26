using Robust.Shared.Serialization;

namespace Content.Shared._Impstation.Thaven;

public partial class ThavenMood
{
    /// <summary>Where the Mood came from, which decides what can take it away.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public ThavenMoodSource Source = ThavenMoodSource.Rolled;

    /// <summary>Tells this Mood from every other one a body has. The server gives it out; 0 means it has none yet.</summary>
    [DataField, ViewVariables]
    public int Id;

    /// <summary>The Fluent text of an ID, or the words themselves when they are none.</summary>
    private static string LocOrText(string text, params (string, object)[] args)
    {
        return text.Length > 0 && IoCManager.Resolve<ILocalizationManager>().TryGetString(text, out var found, args) ? found : text;
    }
}

/// <summary>Where a Mood came from.</summary>
[Serializable, NetSerializable]
public enum ThavenMoodSource : byte
{
    /// <summary>Drawn at random, at the start of the shift or at a cairn.</summary>
    Rolled,

    /// <summary>Picked with the character.</summary>
    Chosen,

    /// <summary>A promise carved in stone.</summary>
    Oath,

    /// <summary>Forced on the Thaven, as an emag does.</summary>
    Wild,

    /// <summary>Written by staff.</summary>
    Staff,
}
