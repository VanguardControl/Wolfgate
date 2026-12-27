using System.Threading.Tasks;
using Content.Client._WG.PersonalFiles;
using Content.Client._WG.PersonalFiles.UI;
using Content.Shared._WG.PersonalFiles;
using Content.Shared._WG.Roles;

namespace Content.Client.Lobby.UI;

/// <summary>The Records tab: the character's personal file. It is asked for when the tab opens, and saved with the character.</summary>
public sealed partial class HumanoidProfileEditor
{
    private WGPersonalFileEditor _personalFile = default!;

    /// <summary>What the server last sent for the slot being edited, or null before it was asked.</summary>
    private WGPersonalFileEvent? _personalFileSaved;

    /// <summary>
    /// The file of the character being edited, once it differs from the saved one. It is sent when the character is saved, and
    /// forgotten when another is opened.
    /// </summary>
    public WGPersonalFileData? PersonalFileDraft { get; private set; }

    /// <summary>Whether an export takes the Private part along. The player ticks it on the tab.</summary>
    public bool ExportPrivateNotes { get; set; }

    private WGPersonalFileSystem PersonalFiles => _entManager.System<WGPersonalFileSystem>();

    private void InitializePersonalFile()
    {
        _personalFile = new WGPersonalFileEditor();
        _personalFile.OnChanged += PersonalFileChanged;
        _personalFile.OnRetry += () => OpenPersonalFile(true);
        _personalFile.OnExportPrivate += on => ExportPrivateNotes = on;
        PersonalFileTab.AddChild(_personalFile);
        TabContainer.SetTabTitle(PersonalFileTab.GetPositionInParent(), Loc.GetString("wg-file-tab"));
        TabContainer.OnTabChanged += _ => OpenPersonalFile();
        PersonalFiles.Saved += PersonalFileSaved;
    }

    private void DisposePersonalFile()
    {
        if (_entManager.TrySystem<WGPersonalFileSystem>(out var files))
            files.Saved -= PersonalFileSaved;
    }

    /// <summary>Lets go of the file of the character being left.</summary>
    private void ForgetPersonalFile()
    {
        PersonalFileDraft = null;
        _personalFileSaved = null;
    }

    /// <summary>Shows the character's file if the tab is open, asking the server for it the first time.</summary>
    private async void OpenPersonalFile(bool again = false)
    {
        if (TabContainer.CurrentTab != PersonalFileTab.GetPositionInParent() || CharacterSlot is not { } slot || PersonalFileCharacter() is not { } character)
            return;

        if (again)
            _personalFileSaved = null;

        if (_personalFileSaved is { } known)
        {
            _personalFile.ShowFile(PersonalFileDraft ?? known.File!, character, known.OldSides, known.Languages, known.Locked);
            return;
        }

        _personalFile.ShowLoading();
        var answer = await PersonalFiles.Ask(slot);

        // Another character may have been opened meanwhile.
        if (Disposed || CharacterSlot != slot || _personalFileSaved != null || PersonalFileCharacter() is not { } current)
            return;

        if (answer?.File == null)
        {
            _personalFile.ShowFailure(answer?.Result ?? WGPersonalFileResult.Failed);
            return;
        }

        _personalFileSaved = answer;
        TakeUnsaved(slot);
        _personalFile.ShowFile(PersonalFileDraft ?? answer.File, current, answer.OldSides, answer.Languages, answer.Locked);
    }

    private WGFileCharacter? PersonalFileCharacter()
    {
        if (Profile == null)
            return null;

        var job = _controller.GetPreferredJob(Profile);
        return new WGFileCharacter(Profile, job.AssignedCompany.Id,
            CustomJobTitleRules.GetTitle(Profile, job.ID, _prototypeManager) ?? job.LocalizedName, PreviewDummy);
    }

    private void PersonalFileChanged()
    {
        var file = _personalFile.File;
        PersonalFileDraft = _personalFileSaved?.File is { } saved && saved.Matches(file) ? null : file.Clone();
        SetDirty();
    }

    /// <summary>A file that wasn't saved comes back as a draft, so nothing typed is lost.</summary>
    private void TakeUnsaved(int slot)
    {
        if (PersonalFiles.TakeUnsaved(slot) is not { } unsaved || PersonalFileDraft != null)
            return;

        PersonalFileDraft = unsaved;
        SetDirty();
    }

    private void PersonalFileSaved(WGPersonalFileSavedEvent ev)
    {
        if (ev.Result == WGPersonalFileResult.Done || ev.Slot != CharacterSlot)
            return;

        TakeUnsaved(ev.Slot);
        OpenPersonalFile();
        _personalFile.ShowNotice(WGPersonalFileEditor.Reason(ev.Result));
    }

    /// <summary>Takes over the file that came with an import. An import without one leaves the saved file alone.</summary>
    private void ImportPersonalFile(WGPersonalFileData? file)
    {
        PersonalFileDraft = file;
        OpenPersonalFile();
    }

    /// <summary>
    /// The file for an export: the unsaved one, else the one the server has. Null, with a log line, when it can't be read. Players
    /// pass exports on, so the Private part only goes along when they ask for it.
    /// </summary>
    private async Task<WGPersonalFileData?> ExportedPersonalFile()
    {
        if (PersonalFileDraft != null || CharacterSlot is not { } slot)
            return ForExport(PersonalFileDraft);

        var answer = await PersonalFiles.Ask(slot);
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
