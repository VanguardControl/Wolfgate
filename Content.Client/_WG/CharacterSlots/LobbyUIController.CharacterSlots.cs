using System.Linq;
using Content.Client._WG.PersonalFiles;
using Content.Shared._WG.CharacterSlots;
using Content.Shared.Preferences;

namespace Content.Client.Lobby;

// Copying a character to a new slot; see Content.Client/_WG/CharacterSlots.
public sealed partial class LobbyUIController
{
    /// <summary>Copies a saved character to a free slot, asking about unsaved edits first.</summary>
    private void WgDuplicateCharacter(int slot)
    {
        if (_profileEditor is { Profile: not null, IsDirty: true })
            OpenSavePanel(Duplicate);
        else
            Duplicate();

        void Duplicate()
        {
            if (_preferencesManager.Preferences is not { } prefs
                || _preferencesManager.Settings is not { } settings
                || prefs.Characters.Count >= settings.MaxCharacterSlots
                || prefs.Characters.GetValueOrDefault(slot) is not HumanoidCharacterProfile original)
                return;

            var names = prefs.Characters.Values.Select(character => character.Name).ToList();
            _preferencesManager.CreateCharacter(WGCharacterCopies.Copy(original, names, augment =>
                _prototypeManager.TryIndex(augment, out var proto) && proto.Price <= 0));

            // The copy is saved at once, and so is its file.
            var taken = prefs.Characters;
            foreach (var (copied, copy) in _preferencesManager.Preferences.Characters)
            {
                if (!taken.ContainsKey(copied))
                    WgCopyPersonalFile(slot, copied, copy.Name);
            }

            // The server takes a saved slot for the selected one; the copy shouldn't be who the player joins as.
            _preferencesManager.SelectCharacter(prefs.SelectedCharacterIndex);
            _characterSetup?.ReloadCharacterPickers();
        }
    }

    /// <summary>Copies a character's personal file, and tells the player if it couldn't be.</summary>
    private async void WgCopyPersonalFile(int from, int to, string name)
    {
        if (!await EntityManager.System<WGPersonalFileSystem>().Copy(from, to, name))
            UIManager.Popup(Loc.GetString("wg-file-copy-failed", ("name", name)));
    }
}
