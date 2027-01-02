# PersonalFiles

Every character has a file that others can ask for: a Personnel, a Medical and a Security part, and a Private one for their player's
own notes. Players write it on the Records tab of the character creator. Each side (`wgFileSide`) keeps its own copies. Nothing in
the round shows a file yet: the terminals, the PDA program, the emergency card, paper and the broker come with later pull requests
and use the methods below.

**What a file holds** (`WGPersonalFileData`): answers to 22 prompts, saved by the prompt's ID, so its wording can change; free text for each
part with the chat's formatting; what the file says about the facts the game knows; the sides with a copy besides the character's
own; and what is ticked for the emergency card, at first the blood type alone. `WGPersonalFileRules.Clean` is the one check for every write: from
the client, from an import and before the database. Text keeps whatever tags were typed, so everything that
shows it goes through `WGFileText`: `Message` for a label, `Markup` inside other markup such as a page, `Plain` for the same without
formatting. They draw nothing but the chat's formatting, so there are no pictures or links. Names and answers are drawn unformatted.

**Facts** are On File, Left Out or False with the player's own words. Untouched, the blood type, allergies and augments are on file and
the rest is left out. A reader gets a false one like any other, and no gap where one is left out. Traits and organs that could be held
against somebody are a fact of their own, Secrets, listed in `wgFileSecrets` (`secrets.yml`): what makes a character a target, a crime, a hidden
weapon, or a habit of a controlled substance. Nothing adult is ever named.

**Who reads what** is one table, `WGFileReaders`. Doctors and cyborg doctors read Medical; officers and heads read Personnel and Security;
ship AIs aboard a ship or station of the side, ghosts and mentors read all three; the Overseer reads the charges in other sides'
Security files; for officers of a player company and chaplains the answer is `Ask`, and the person has to agree first. The Private
part opens to nobody in the round. `wgFileSide` says whose card counts as what (`sides.yml`): sets of access levels, or a job together with
the side's crew access. A card's title counts for every job of that name, as two are called Detective.

| Side | Doctors | Officers | Heads |
|---|---|---|---|
| Trans-Solar Federation | Corpsman | Fireteam Leader, Captain, Colonel, Detective | Colonel |
| Phaethon Dynasty | Jarrah | Asvaran, Denasvar, Tarkhan, Ambassador, Prince, Grand Vizier, Spasaka | Tarkhan, Ambassador, Prince, Grand Vizier |
| Union | Serzhant | Serzhant, Commissar | Commissar |
| Astraeus | Field Researcher | Enforcer, Envoy | Envoy |
| Caelestinus | Emergency Responder, Director of Care | Judge | Overseer |

Everybody without a side is filed with Caelestinus: Vagrants, Mercenaries, the Mieyo and the Underground, who pass for Vagrants
(`WGLobbyManifestSystem.IsCovert`). The Viper Group is filed with nobody. A side a character was ever filed with keeps its copy (`filed_with`).

**In the round** (`WGPersonalFileSystem`, server):

| Method | For |
|---|---|
| `People()` | the public entries of all who arrived this round, by name: what a terminal lists |
| `TryGetFile(number)`, `TryGetFile(body)`, `FilesNamed(name)` | a file by its number, by the body that arrived with it, or by a name on a card |
| `Reading(reader, file, kind, side)` | No, Charges Only, Ask or Yes |
| `Read(reader, file, kind, side, agreed)` | what this reader gets, or null; notes who opened it |
| `ReadAs(session, role, file, kind, side)` | the same for a tool outside the round, such as a mentor's |
| `MayWrite`, `AddEntry(writer, file, kind, side, text)` | entries, with every check |
| `AddEntry(file, entry)` | an entry without checks, for the game and for forgeries |
| `CardOf(file)` | the emergency card |
| `WGRoundFile.Copies`, `.Openings` | each side's copy, which can be changed for the round, and who opened the file |

The register goes by the name and job a character arrived with, and doesn't follow a disguise. A body finds its own file through a
component. Whatever names somebody by what they carry, such as the emergency card on a loose ID or a terminal that takes an ID,
has to look at the card in hand and use `FilesNamed` with the name on it. Reading goes by the reader's card in the same way, so a stolen
one works. `WGFileViews` builds what a reader gets, and the client's `WGFileRecordCard` draws it in the look of the examine card.

**Entries by others.** A Medical Note, Commendation, Reprimand, Charge or Remark goes in the copy of the side it was written for, signed
with the card the writer presents: at most three a minute, five from one author and thirty in all in one file and round. It is in the
database at once. After the round its player keeps or drops it. One they never decide on is deleted when the file is read, or the
entry decided on, more than 14 days later; dropped and removed ones are kept for 90 days from then, so staff can put them back. Later rounds show the
kept ones only, up to 60. A forged entry is never offered to them.

**Prompts** are `wgFilePrompt`: part, label, hint, order, length, whether the answer can go on the card, and suggestions for everybody, by side,
for Vagrants and by species. Languages fills itself in from the species, body and traits. Fill In for Me (`WGFileFiller`) fills the empty
prompts of the open page, and gives those it filled before another suggestion. A renamed prompt or side needs an entry in
`WGLegacyPrototypeIds`.

**The Records tab** (`WGPersonalFileEditor`, `HumanoidProfileEditor.PersonalFiles.cs`) asks for the file when it is opened. Nothing is sent before,
and the file is no part of the profile that every login sends. Changes are a draft until the character is saved, and a file that the
server refused comes back as one. A slot is always one of the sender's own, and a player can save five times a minute. A new character has no
row in the database until its first save is done, so the server holds its file until then: `ServerPreferencesManager` reports each save and
deletion through `CharacterWrite`. A file that overtakes its character's message waits as well, because the name doesn't match yet. A slot gets a
new number when its character is deleted (`SlotUse`), and files, entries and lookups under way carry the number they began with, so none of them
ends up with the next character in the slot.
Preview As builds its records with the code the server sends them with.

**Export and import.** An export has the file in `personalFile`, beside the profile, without the Private part unless the player ticks a
box, since players pass exports on. If the file can't be read, nothing is exported and the player is told. An import replaces the parts it has something in and leaves the others as they are
(`WGPersonalFileRules.Merge`), and the tab names those. The sides and the emergency card come with every file. Duplicate in the character list copies the file too.

**For staff.** The Files tab of the Player Panel (`WGPersonalFileSection`, needs Admin) shows every part, takes out a text or an entry, puts an entry back, locks
the player's files and lists what happened to them. A lock is on the account (`wolfgate_personal_file_lock`), so it covers characters made
later and stays when one is deleted. Every change, opening, entry and staff action is in the admin log (`WGPersonalFile`). The changes carry
the new text, which makes the log the file's history; of the Private part it says only that it changed.

**Settings.** `wg.files.enabled` for all of it, `wg.files.entries` for writing in the files of others, `wg.files.card`, `wg.files.paper` and
`wg.files.broker` for what comes later, `wg.files.max_length` (4000) for the free text of a part, `wg.files.staff_private` (on) for staff
and the Private part. The tab tells players which it is.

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
- [`Content.Server/_WG/PersonalFiles/WGPersonalFileSection.cs`](WGPersonalFileSection.cs)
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
- [`Content.Shared/_WG/PersonalFiles/WGFileFiller.cs`](../../../Content.Shared/_WG/PersonalFiles/WGFileFiller.cs)
- [`Content.Shared/_WG/PersonalFiles/WGFileNames.cs`](../../../Content.Shared/_WG/PersonalFiles/WGFileNames.cs)
- [`Content.Shared/_WG/PersonalFiles/WGFileReading.cs`](../../../Content.Shared/_WG/PersonalFiles/WGFileReading.cs)
- [`Content.Shared/_WG/PersonalFiles/WGFileText.cs`](../../../Content.Shared/_WG/PersonalFiles/WGFileText.cs)
- [`Content.Shared/_WG/PersonalFiles/WGFileViews.cs`](../../../Content.Shared/_WG/PersonalFiles/WGFileViews.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFileCVars.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFileCVars.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFileData.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFileData.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFileEvents.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFileEvents.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFileFacts.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFileFacts.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFilePanelData.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFilePanelData.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFilePrototypes.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFilePrototypes.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFileRules.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFileRules.cs)
- [`Content.Shared/_WG/PersonalFiles/WGPersonalFileView.cs`](../../../Content.Shared/_WG/PersonalFiles/WGPersonalFileView.cs)

### Client

- [`Content.Client/_WG/PersonalFiles/HumanoidProfileEditor.PersonalFiles.cs`](../../../Content.Client/_WG/PersonalFiles/HumanoidProfileEditor.PersonalFiles.cs)
- [`Content.Client/_WG/PersonalFiles/UI/WGFileColumns.cs`](../../../Content.Client/_WG/PersonalFiles/UI/WGFileColumns.cs)
- [`Content.Client/_WG/PersonalFiles/UI/WGFilePromptField.cs`](../../../Content.Client/_WG/PersonalFiles/UI/WGFilePromptField.cs)
- [`Content.Client/_WG/PersonalFiles/UI/WGFileRecordCard.cs`](../../../Content.Client/_WG/PersonalFiles/UI/WGFileRecordCard.cs)
- [`Content.Client/_WG/PersonalFiles/UI/WGFileTextBox.cs`](../../../Content.Client/_WG/PersonalFiles/UI/WGFileTextBox.cs)
- [`Content.Client/_WG/PersonalFiles/UI/WGPersonalFileEditor.cs`](../../../Content.Client/_WG/PersonalFiles/UI/WGPersonalFileEditor.cs)
- [`Content.Client/_WG/PersonalFiles/WGPersonalFileControl.cs`](../../../Content.Client/_WG/PersonalFiles/WGPersonalFileControl.cs)
- [`Content.Client/_WG/PersonalFiles/WGPersonalFileSystem.cs`](../../../Content.Client/_WG/PersonalFiles/WGPersonalFileSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/PersonalFiles/WGPersonalFileTabTest.cs`](../../../Content.IntegrationTests/Tests/_WG/PersonalFiles/WGPersonalFileTabTest.cs)
- [`Content.IntegrationTests/Tests/_WG/PersonalFiles/WGPersonalFileTest.cs`](../../../Content.IntegrationTests/Tests/_WG/PersonalFiles/WGPersonalFileTest.cs)

### Unit tests

- [`Content.Tests/_WG/PersonalFiles/WGPersonalFileRulesTest.cs`](../../../Content.Tests/_WG/PersonalFiles/WGPersonalFileRulesTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/PersonalFiles/prompts.yml`](../../../Resources/Prototypes/_WG/PersonalFiles/prompts.yml)
- [`Resources/Prototypes/_WG/PersonalFiles/secrets.yml`](../../../Resources/Prototypes/_WG/PersonalFiles/secrets.yml)
- [`Resources/Prototypes/_WG/PersonalFiles/sides.yml`](../../../Resources/Prototypes/_WG/PersonalFiles/sides.yml)

### Localization

- [`Resources/Locale/en-US/_WG/PersonalFiles/personal-files.ftl`](../../../Resources/Locale/en-US/_WG/PersonalFiles/personal-files.ftl)
- [`Resources/Locale/en-US/_WG/PersonalFiles/prompts.ftl`](../../../Resources/Locale/en-US/_WG/PersonalFiles/prompts.ftl)
- [`Resources/Locale/en-US/_WG/PersonalFiles/records-tab.ftl`](../../../Resources/Locale/en-US/_WG/PersonalFiles/records-tab.ftl)
- [`Resources/Locale/en-US/_WG/PersonalFiles/staff.ftl`](../../../Resources/Locale/en-US/_WG/PersonalFiles/staff.ftl)

## Non-modular edits

- [`Content.Client/Lobby/LobbyUIController.cs`](../../../Content.Client/Lobby/LobbyUIController.cs): the character's file is saved after the character
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml): the character's personal file, filled in by HumanoidProfileEditor.PersonalFiles.cs
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs)
  - the tab shows the name and job as they are now
  - an imported file is unsaved too
  - it belongs to the character being left
  - after the doll, which is the photo on the preview
  - the file comes along
  - what the import has nothing on stays, so the saved file is read first
  - the file is read first, so a failure leaves no half export behind
  - the file goes along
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
