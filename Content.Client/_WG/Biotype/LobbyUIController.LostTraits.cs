namespace Content.Client.Lobby;

public sealed partial class LobbyUIController
{
    /// <summary>Slots whose player was told about a lost trait; the editor is made anew for every lobby.</summary>
    private readonly HashSet<int> _toldLostTraits = new();

    /// <summary>True the first time it is asked about a character slot.</summary>
    public bool TellLostTraits(int slot) => _toldLostTraits.Add(slot);
}
