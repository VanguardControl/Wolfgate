using System.Threading.Tasks;
using Content.Client._WG.PersonalFiles;
using Content.Shared._WG.PersonalFiles;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    /// <summary>
    /// The file of the character being edited, once it differs from the saved one: so far only one that was imported. It is sent
    /// when the character is saved, and forgotten when another is opened.
    /// </summary>
    public WGPersonalFileData? PersonalFileDraft { get; private set; }

    /// <summary>Whether an export takes the Private part along. The player ticks it for each export they want it in.</summary>
    public bool ExportPrivateNotes { get; set; }

    /// <summary>Takes over the file that came with an import. An import without one leaves the saved file alone.</summary>
    private void ImportPersonalFile(WGPersonalFileData? file)
    {
        PersonalFileDraft = file;
    }

    /// <summary>
    /// The file for an export: the unsaved one, else the one the server has. Null, with a log line, when it can't be read. Players
    /// pass exports on, so the Private part only goes along when they ask for it.
    /// </summary>
    private async Task<WGPersonalFileData?> ExportedPersonalFile()
    {
        if (PersonalFileDraft != null || CharacterSlot is not { } slot)
            return ForExport(PersonalFileDraft);

        var answer = await _entManager.System<WGPersonalFileSystem>().Ask(slot);
        if (answer?.File == null)
            _sawmill.Warning($"Exporting slot {slot} without its personal file: {answer?.Result}");

        return ForExport(answer?.File);
    }

    private WGPersonalFileData? ForExport(WGPersonalFileData? file)
    {
        if (file == null || ExportPrivateNotes)
            return file;

        file = file.Clone();
        WGPersonalFileRules.TakePrivate(file, _prototypeManager);
        return file;
    }
}
