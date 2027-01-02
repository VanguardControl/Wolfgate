namespace Content.Shared._WG.Lattice;

/// <summary>
/// Raised on the server for text a character is about to put down in writing: paper, a label, a PDA note, a message,
/// an announcement. A handler may change what gets written. <c>On</c> is the paper, if it is one.
/// </summary>
[ByRefEvent]
public record struct WGWrittenTextEvent(EntityUid Writer, string Text, EntityUid? On = null)
{
    /// <summary>The text as the writer manages to put it down. Nothing listens on the client, which gets it back unchanged.</summary>
    public static string Apply(IEntityManager entities, EntityUid writer, string text, EntityUid? on = null)
    {
        var ev = new WGWrittenTextEvent(writer, text, on);
        entities.EventBus.RaiseEvent(EventSource.Local, ref ev);
        return ev.Text;
    }
}
