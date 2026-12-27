# PersonalFiles

Every character has a file that others can ask for: a Personnel, a Medical and a Security part, and a Private one that only
its player ever sees. Each side (`wgFileSide`) keeps its own copies. This is the base: storage, rules, the round's register and
the messages. There is no window, terminal, card, paper or broker yet.

**What a file holds** (`WGPersonalFileData`): answers to prompts, saved by the prompt's ID, so its wording can change; free text
for each part; what the file says about the facts the game knows, which are blood type, allergies, augments, biotype and traits; the sides
that have a copy besides the character's own; and what is ticked for the emergency card, at first the blood type alone. A fact is On File,
Left Out or False with the player's own words. A reader gets a false one like any other, and no gap where one is left out.
`WGPersonalFileRules.Clean` is the one check for every write: from the client, from an import and before the database.

**Entries by others.** A Medical Note, Commendation, Reprimand, Charge or Remark goes in the copy of the side it was written for, signed
with the card the writer presents, at most three a minute. It is in the database at once. During the round whoever opens that part
reads it. After the round its player keeps or drops it. One they never decide on is deleted when the file is read, or the entry decided
on, more than 14 days later. Later rounds show the kept ones only, up to 60. The player isn't told of entries in a round that is
still running, and can't decide on them. A forged entry is never offered to them.

**In the round** (`WGPersonalFileSystem`, server):

| Method | For |
|---|---|
| `People()` | the public entries of all who arrived this round, by name: what a terminal lists |
| `TryGetFile(number)`, `TryGetFile(body)`, `FilesNamed(name)` | a file by its number, by the body that arrived with it, or by a name on a card |
| `MayRead(reader, file, kind, side)` | whether the reader's card opens a part at a side |
| `Read(reader, file, kind, side)` | what this reader gets, or null; notes who opened it |
| `MayWrite`, `AddEntry(writer, file, kind, side, text)` | entries, with every check |
| `AddEntry(file, entry)` | an entry without checks, for the game and for forgeries |
| `CardOf(file)` | the ticked lines of the emergency card |
| `WGRoundFile.Copies`, `.Openings` | each side's copy, which can be changed for the round, and who opened the file |

The register goes by the name and job a character arrived with, and doesn't follow a disguise. A body finds its own file through a
component. Whatever names somebody by what they carry, such as the emergency card on a loose ID or a terminal that takes an ID,
has to look at the card in hand and use `FilesNamed` with the name on it. Reading goes by the reader's card in the same way, so a stolen
one works. Ghosts and AIs read nothing. An Underground member has no job in the register but the one on their card, and is filed with
Caelestinus like a Vagrant (`WGLobbyManifestSystem.IsCovert`).

**Sides** are in `Resources/Prototypes/_WG/PersonalFiles/sides.yml`: companies, calendar (`wgReckoning`), crew access, and for each part
the access levels or jobs that open it. Medics have no access level of their own on any side, so the Medical part goes by the job on the
card together with the side's crew access. **Prompts** are `wgFilePrompt`: part, label, suggestions, filters by species and side, order,
length, and whether the answer can go on the card. A renamed prompt or side needs an entry in `WGLegacyPrototypeIds`.

**Reading and writing one's own.** The client's `WGPersonalFileSystem` has `Ask(slot)`, `Save(slot, name, file)` and
`Decide(entry, keep)`. Nothing is sent before it is asked for, and the file is no part of the profile that every login sends. A slot is
always one of the sender's own. A new character has no row in the database until its first save is done, so the server holds
its file until then: `ServerPreferencesManager` reports each save and deletion through `CharacterWrite`. A file that overtakes its
character's message waits as well, because the name doesn't match yet. A deleted character takes a waiting file with it.

**Export and import.** The export has the file in `personalFile`, beside the profile. The client asks the server for it when the
player exports. An imported one stays a draft in the editor (`PersonalFileDraft`) until the character is saved. An export without a file
leaves the saved one alone.

Not done yet: Duplicate in the character list copies the character without its file. The copy is saved at once and isn't opened in the editor, which
is where a draft lives; it comes with the Records tab.

**For staff.** `StaffFilesAsync`, `StaffRemoveTextAsync`, `StaffSetEntryAsync`, `StaffLockAsync` and `StaffHistoryAsync` are for a section of
the Player Panel, which checks who may call them. A lock is on the account (`wolfgate_personal_file_lock`), so it covers characters made
later and stays when one is deleted. Every change, opening, entry and staff action is in the admin log (`WGPersonalFile`). The changes carry
the new text, which makes the log the file's history; of the Private part it says only that it changed. Staff can read and take
out what is in that part only while `wg.files.staff_private` is on. Off, they learn that there is something.

**Settings.** `wg.files.enabled` for all of it, `wg.files.entries` for writing in the files of others, `wg.files.card`, `wg.files.paper` and
`wg.files.broker` for what comes later, `wg.files.max_length` (4000) for the free text of a part, `wg.files.staff_private`
(off) for staff and the Private part.

Rollback: the tables `wolfgate_personal_file` and `wolfgate_personal_file_entry` are left alone. They hold what players wrote, which is
worth nothing in the game, and both go with the character. `wolfgate_personal_file_lock` is a staff record and is left alone as well.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/PersonalFiles/ServerDbBase.PersonalFiles.cs`](ServerDbBase.PersonalFiles.cs)
- [`Content.Server/_WG/PersonalFiles/ServerDbManager.PersonalFiles.cs`](ServerDbManager.PersonalFiles.cs)
- [`Content.Server/_WG/PersonalFiles/WGPersonalFileChanges.cs`](WGPersonalFileChanges.cs)
- [`Content.Server/_WG/PersonalFiles/WGPersonalFileComponent.cs`](WGPersonalFileComponent.cs)
- [`Content.Server/_WG/PersonalFiles/WGPersonalFileRows.cs`](WGPersonalFileRows.cs)
- [`Content.Server/_WG/PersonalFiles/WGPersonalFileSystem.cs`](WGPersonalFileSystem.cs)
- [`Content.Server/_WG/PersonalFiles/WGPersonalFileSystem.Entries.cs`](WGPersonalFileSystem.Entries.cs)
- [`Content.Server/_WG/PersonalFiles/WGPersonalFileSystem.Own.cs`](WGPersonalFileSystem.Own.cs)
- [`Content.Server/_WG/PersonalFiles/WGPersonalFileSystem.Reading.cs`](WGPersonalFileSystem.Reading.cs)
- [`Content.Server/_WG/PersonalFiles/WGPersonalFileSystem.Staff.cs`](WGPersonalFileSystem.Staff.cs)
- [`Content.Server/_WG/PersonalFiles/WGRateWindow.cs`](WGRateWindow.cs)
- [`Content.Server/_WG/PersonalFiles/WGRoundFile.cs`](WGRoundFile.cs)

### Shared

- [`Content.Shared/_WG/PersonalFiles/HumanoidProfileExport.PersonalFiles.cs`](../../../Content.Shared/_WG/PersonalFiles/HumanoidProfileExport.PersonalFiles.cs)
- [`Content.Shared/_WG/PersonalFiles/SharedHumanoidAppearanceSystem.PersonalFiles.cs`](../../../Content.Shared/_WG/PersonalFiles/SharedHumanoidAppearanceSystem.PersonalFiles.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFileCVars.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFileCVars.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFileData.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFileData.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFileEvents.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFileEvents.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFileFacts.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFileFacts.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFilePrototypes.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFilePrototypes.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFileRules.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFileRules.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFileView.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFileView.cs)

### Client

- [`Content.Client/_WG/PersonalFiles/HumanoidProfileEditor.PersonalFiles.cs`](../../../Content.Client/_WG/PersonalFiles/HumanoidProfileEditor.PersonalFiles.cs)
- [`Content.Client/_WG/PersonalFiles/WGPersonalFileSystem.cs`](../../../Content.Client/_WG/PersonalFiles/WGPersonalFileSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/PersonalFiles/WGPersonalFileTest.cs`](../../../Content.IntegrationTests/Tests/_WG/PersonalFiles/WGPersonalFileTest.cs)

### Unit tests

- [`Content.Tests/_WG/PersonalFiles/WGPersonalFileRulesTest.cs`](../../../Content.Tests/_WG/PersonalFiles/WGPersonalFileRulesTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/PersonalFiles/sides.yml`](../../../Resources/Prototypes/_WG/PersonalFiles/sides.yml)

### Localization

- [`Resources/Locale/en-US/_WG/PersonalFiles/personal-files.ftl`](../../../Resources/Locale/en-US/_WG/PersonalFiles/personal-files.ftl)

## Non-modular edits

- [`Content.Client/Lobby/LobbyUIController.cs`](../../../Content.Client/Lobby/LobbyUIController.cs): the character's file is saved after the character
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs)
  - an imported file is unsaved too
  - it belongs to the character being left
  - the file comes along
  - the server is asked for the file only now
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - what is on file about a character, and what others wrote in it
  - one file for a character, which goes with the character and takes its entries along
- [`Content.Server/Preferences/Managers/ServerPreferencesManager.cs`](../../Preferences/Managers/ServerPreferencesManager.cs)
  - a new character's file waits for the character's first save
  - a file for the next character in the slot waits for the deletion
  - a file still waiting goes with its character
- [`Content.Shared.Database/LogType.cs`](../../../Content.Shared.Database/LogType.cs): personal files written, read and changed
- [`Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs`](../../../Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs)
  - an export carries the character's file
  - and an import brings it back

<!-- WOLFGATE-GENERATED END -->
