using System.Linq;
using System.Threading.Tasks;
using Content.Client._WG.PersonalFiles;
using Content.Client._WG.PersonalFiles.UI;
using Content.Shared._WG.PersonalFiles;
using Content.Shared._WG.Roles;
using Content.Shared.Preferences;

namespace Content.Client.Lobby.UI;

/// <summary>The Records tab: the character's personal file. It is asked for when the tab opens, and saved with the character.</summary>
public sealed partial class HumanoidProfileEditor
{
    private WGPersonalFileEditor _personalFile = default!;

    /// <summary>What the server last sent for the slot being edited, or null before it was asked.</summary>
    private WGPersonalFileEvent? _personalFileSaved;

    /// <summary>The profile the tab was last shown for.</summary>
    private HumanoidCharacterProfile? _personalFileProfile;

    /// <summary>The body in the preview the tab was last shown with. Show Clothing replaces it and leaves the profile.</summary>
    private EntityUid _personalFileDoll;

    /// <summary>
    /// The file of the character being edited, once it differs from the saved one. It is sent when the character is saved, and
    /// forgotten when another is opened.
    /// </summary>
    public WGPersonalFileData? PersonalFileDraft { get; private set; }

    /// <summary>Whether an export takes the Private part along. The player ticks it on the tab.</summary>
    public bool ExportPrivateNotes
    {
        get => _personalFile.ExportPrivate;
        set => _personalFile.ExportPrivate = value;
    }

    /// <summary>What an import left as it was, said above the file until another character is opened.</summary>
    private string? _personalFileNotice;

    private WGPersonalFileSystem PersonalFiles => _entManager.System<WGPersonalFileSystem>();

    private void InitializePersonalFile()
    {
        _personalFile = new WGPersonalFileEditor();
        _personalFile.OnChanged += PersonalFileChanged;
        _personalFile.OnRetry += () => OpenPersonalFile(true);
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

    /// <summary>Lets go of the file of the character being left, and of what the player ticked for it.</summary>
    private void ForgetPersonalFile()
    {
        _personalFile.CloseWindows();
        PersonalFileDraft = null;
        _personalFileSaved = null;
        _personalFileNotice = null;
        ExportPrivateNotes = false;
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
            ShowPersonalFile(known, character);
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
        ShowPersonalFile(answer, current);
    }

    private void ShowPersonalFile(WGPersonalFileEvent saved, WGFileCharacter character)
    {
        _personalFileProfile = character.Profile;
        _personalFileDoll = character.Doll;
        _personalFile.ShowFile(PersonalFileDraft ?? saved.File!, character, saved.OldSides, saved.Spoken, saved.Locked);
        if (_personalFileNotice != null && !saved.Locked)
            _personalFile.ShowNotice(_personalFileNotice);
    }

    /// <summary>Follows a change of the character or their body while the tab is open, such as of the name above it. The draft stays.</summary>
    private void FollowPersonalFile()
    {
        if (_personalFileSaved == null || ReferenceEquals(Profile, _personalFileProfile) && PreviewDummy == _personalFileDoll
            || TabContainer.CurrentTab != PersonalFileTab.GetPositionInParent() || PersonalFileCharacter() is not { } character)
            return;

        _personalFileProfile = character.Profile;
        _personalFileDoll = character.Doll;
        _personalFile.ShowCharacter(character);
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

    /// <summary>
    /// What an import makes of the character's file, and a line about what stays. An import replaces only what it has something on,
    /// so the server is asked for the file first. Nothing changes before <see cref="ShowImportedFile"/>.
    /// </summary>
    public async Task<(WGPersonalFileData? File, string? Notice)> MergeImportedFile(WGPersonalFileData? imported)
    {
        if (CharacterSlot is not { } slot)
            return (PersonalFileDraft, null);

        TakeUnsaved(slot);
        if (imported == null)
            return (PersonalFileDraft, Loc.GetString("wg-file-tab-import-none"));

        if (PersonalFileDraft == null)
        {
            var answer = await PersonalFiles.Ask(slot);
            if (answer?.File == null)
            {
                return (PersonalFileDraft, answer?.Result is WGPersonalFileResult.Off or WGPersonalFileResult.NotStored
                    ? null
                    : Loc.GetString("wg-file-tab-import-failed"));
            }

            return Merge(imported, PersonalFileDraft ?? answer.File);
        }

        return Merge(imported, PersonalFileDraft);
    }

    private (WGPersonalFileData? File, string? Notice) Merge(WGPersonalFileData imported, WGPersonalFileData existing)
    {
        var merged = WGPersonalFileRules.Merge(imported, existing, _prototypeManager, out var kept);
        var parts = kept.Select(WGFileNames.Part).ToList();
        return (merged, parts.Count == 0 ? null : Loc.GetString("wg-file-tab-import-kept", ("parts", string.Join(", ", parts))));
    }

    /// <summary>Takes over what <see cref="MergeImportedFile"/> made, once the imported character is open.</summary>
    public void ShowImportedFile((WGPersonalFileData? File, string? Notice) import)
    {
        (PersonalFileDraft, _personalFileNotice) = import;
        OpenPersonalFile();
    }

    /// <summary>
    /// The file for an export: the unsaved one, else the one the server has. If that can't be read, the player is told and there is nothing
    /// to export yet. Players pass exports on, so the Private part only goes along if they had asked for it when they pressed Export.
    /// </summary>
    public async Task<(WGPersonalFileData? File, bool Ready)> ExportedPersonalFile()
    {
        var withPrivate = ExportPrivateNotes;
        if (PersonalFileDraft != null || CharacterSlot is not { } slot)
            return (ForExport(PersonalFileDraft, withPrivate), true);

        // Where files are off or can't be stored, there is none to miss.
        if (await PersonalFiles.Ask(slot) is { } answer
            && (answer.File != null || answer.Result is WGPersonalFileResult.Off or WGPersonalFileResult.NotStored))
            return (ForExport(answer.File, withPrivate), true);

        UserInterfaceManager.Popup(Loc.GetString("wg-file-tab-export-failed"));
        return (null, false);
    }

    private WGPersonalFileData? ForExport(WGPersonalFileData? file, bool withPrivate)
    {
        if (file == null || withPrivate)
            return file;

        file = file.Clone();
        WGPersonalFileRules.TakePrivate(file, _prototypeManager);
        return file;
    }
}
