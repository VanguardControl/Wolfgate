#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.RaceHuman;
using Content.Server._WG.PersonalFiles;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._Mono.Company;
using Content.Shared._WG.PersonalFiles;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.PersonalFiles;

/// <summary>Personal files are saved, reach only those whose card opens them, and take entries that their player keeps or drops.</summary>
[TestFixture]
[TestOf(typeof(WGPersonalFileSystem))]
public sealed class WGPersonalFileTest
{
    private const int Slot = 0;
    private const string Name = "Ines Halloran";

    private static readonly ProtoId<WGFilePromptPrototype> Birthplace = "WGPersonalFileTestBirthplace";
    private static readonly ProtoId<WGFilePromptPrototype> Wishes = "WGPersonalFileTestWishes";
    private static readonly ProtoId<WGFileSidePrototype> Federation = "WGFileSideFederation";
    private static readonly ProtoId<WGFileSidePrototype> Dynasty = "WGFileSideDynasty";
    private static readonly ProtoId<WGFileSidePrototype> Union = "WGFileSideUnion";
    private static readonly ProtoId<WGFileSidePrototype> Astraeus = "WGFileSideAstraeus";
    private static readonly ProtoId<WGFileSidePrototype> Station = "WGFileSideCaelestinus";

    [TestPrototypes]
    private const string Prototypes = @"
- type: wgFilePrompt
  id: WGPersonalFileTestBirthplace
  file: Personnel
  label: wg-file-fact-none

- type: wgFilePrompt
  id: WGPersonalFileTestWishes
  file: Medical
  label: wg-file-fact-none
  card: true
";

    private static readonly PoolSettings Settings = new() { Connected = true, Dirty = true };

    private static WGPersonalFileData Written()
    {
        return new WGPersonalFileData
        {
            Texts = new()
            {
                [WGFileKind.Personnel] = "personnel text",
                [WGFileKind.Medical] = "medical text",
                [WGFileKind.Security] = "security text",
                [WGFileKind.Private] = "private text",
            },
            Answers = new() { [Birthplace] = "Vetrograd", [Wishes] = "No surgery" },
            Facts = new() { [WGFileFact.Allergies] = new WGFactLine(WGFactStatement.False, "None at all") },
            Sides = new() { Dynasty },
            CardPrompts = new() { Wishes },
        };
    }

    /// <summary>Saves a character in a slot and waits until the database has them.</summary>
    private static async Task SaveCharacter(TestPair pair, int slot, HumanoidCharacterProfile profile)
    {
        var prefs = pair.Server.ResolveDependency<IServerPreferencesManager>();
        Task? saving = null;
        await pair.Server.WaitPost(() => saving = prefs.SetProfile(pair.Player!.UserId, slot, profile));
        await Done(pair, saving!);
    }

    /// <summary>
    /// Saves a character who has never had a file. The pair's database keeps what an earlier test left in the slot, so whoever was
    /// there is deleted first.
    /// </summary>
    private static async Task NewCharacter(TestPair pair, int slot = Slot)
    {
        await pair.Server.ResolveDependency<IServerDbManager>().SaveCharacterSlotAsync(pair.Player!.UserId, null, slot);
        await SaveCharacter(pair, slot, Character());
    }

    /// <summary>A slot without a character.</summary>
    private static async Task<int> FreeSlot(TestPair pair)
    {
        var taken = pair.Server.ResolveDependency<IServerPreferencesManager>().GetPreferences(pair.Player!.UserId).Characters;
        var stored = await pair.Server.ResolveDependency<IServerDbManager>().GetProfileIdsAsync(pair.Player!.UserId.UserId);
        return Enumerable.Range(1, 29).First(slot => !taken.ContainsKey(slot) && !stored.ContainsKey(slot));
    }

    /// <summary>Ticks both sides until a condition holds.</summary>
    private static async Task Until(TestPair pair, Func<Task<bool>> condition, string what)
    {
        for (var tick = 0; tick < 600; tick++)
        {
            if (await condition())
                return;

            await pair.RunTicksSync(1);
        }

        Assert.Fail($"Waited 600 ticks for {what}.");
    }

    /// <summary>Ticks both sides until work started on the server is done.</summary>
    private static async Task Done(TestPair pair, Task work)
    {
        await Until(pair, () => Task.FromResult(work.IsCompleted), "the server's database work");
        await work;
    }

    /// <summary>Starts work on the server and returns what comes of it.</summary>
    private static async Task<T> Run<T>(TestPair pair, Func<Task<T>> work)
    {
        Task<T>? running = null;
        await pair.Server.WaitPost(() => running = work());
        await Done(pair, running!);
        return await running!;
    }

    private static HumanoidCharacterProfile Character(string name = Name)
    {
        return HumanoidCharacterProfile.DefaultWithSpecies("Human").WithName(name);
    }

    private static async Task SaveFile(TestPair pair, int slot, string name, WGPersonalFileData file)
    {
        await pair.Server.WaitAssertion(() =>
            Assert.That(pair.Server.System<WGPersonalFileSystem>().SaveOwn(pair.Player!, slot, name, file), Is.Null, "The file was refused."));
    }

    /// <summary>Waits until the database holds a file that fits, and returns it.</summary>
    private static async Task<WGStoredPersonalFile> Stored(TestPair pair, int slot, Func<WGStoredPersonalFile, bool> fits)
    {
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        WGStoredPersonalFile? stored = null;
        await Until(pair, async () =>
        {
            stored = await db.GetPersonalFileAsync(pair.Player!.UserId.UserId, slot);
            return stored != null && fits(stored);
        }, $"the file in slot {slot}");
        return stored!;
    }

    private static Task<WGPersonalFileEvent> OwnFile(TestPair pair, int slot)
    {
        return Run(pair, () => pair.Server.System<WGPersonalFileSystem>().OwnFile(pair.Player!, slot));
    }

    private static HumanoidCharacterProfile Profile(TestPair pair, int slot)
    {
        return (HumanoidCharacterProfile) pair.Server.ResolveDependency<IServerPreferencesManager>().GetPreferences(pair.Player!.UserId).Characters[slot];
    }

    /// <summary>Has the saved character arrive for a company, and waits for the file to load.</summary>
    private static async Task<WGRoundFile> Arrive(TestPair pair, TestMapData map, string company)
    {
        WGRoundFile? file = null;
        await pair.Server.WaitPost(() =>
        {
            var entMan = pair.Server.EntMan;
            var body = Person(entMan, map);
            entMan.System<MetaDataSystem>().SetEntityName(body, Name);
            entMan.EnsureComponent<CompanyComponent>(body).CompanyName = company;
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.GetOrCreateMind(pair.Player!.UserId), body);
            file = entMan.System<WGPersonalFileSystem>().Register(Arrival(entMan, pair, body));
        });
        await Until(pair, () => Task.FromResult(file!.Loaded), "the arrival's file to load");
        return file!;
    }

    private static PlayerSpawnCompleteEvent Arrival(IEntityManager entMan, TestPair pair, EntityUid body)
    {
        var station = entMan.SpawnAttachedTo(null, entMan.GetComponent<TransformComponent>(body).Coordinates);
        return new PlayerSpawnCompleteEvent(body, pair.Player!, null, false, true, 1, station, Profile(pair, Slot));
    }

    private static EntityUid Person(IEntityManager entMan, TestMapData map)
    {
        var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        VacuumProof.Protect(entMan, body);
        return body;
    }

    /// <summary>Somebody holding a card with these access levels and this job's title.</summary>
    private static EntityUid Reader(IEntityManager entMan, TestMapData map, string? job, params string[] levels)
    {
        var body = Person(entMan, map);
        var card = entMan.SpawnAttachedTo("PassengerIDCard", map.GridCoords);
        Levels(entMan, card, levels);
        var cards = entMan.System<SharedIdCardSystem>();
        cards.TryChangeFullName(card, $"Reader {body.Id}");
        if (job != null)
            cards.TryChangeJobTitle(card, IoCManager.Resolve<IPrototypeManager>().Index<JobPrototype>(job).LocalizedName);
        Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(body, card, checkActionBlocker: false), "The reader can't hold a card.");
        return body;
    }

    private static void Levels(IEntityManager entMan, EntityUid uid, IEnumerable<string> levels)
    {
        entMan.EnsureComponent<AccessComponent>(uid);
        entMan.System<SharedAccessSystem>().TrySetTags(uid, levels.Select(level => new ProtoId<AccessLevelPrototype>(level)).ToList());
    }

    [Test]
    public async Task AFileIsSavedAndComesBack()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        await NewCharacter(pair);
        await SaveFile(pair, Slot, Name, Written());
        var stored = await Stored(pair, Slot, file => file.File != null);
        Assert.That(WGPersonalFileRows.FromRow(stored.File).Matches(Written()), "The database holds something else than what was written.");

        // The client asks for it and gets all of it, the Private part included.
        Task<WGPersonalFileEvent?>? asked = null;
        await pair.Client.WaitPost(() => asked = pair.Client.System<Content.Client._WG.PersonalFiles.WGPersonalFileSystem>().Ask(Slot));
        await Until(pair, () => Task.FromResult(asked!.IsCompleted), "the server's answer");
        var own = (await asked!)!;
        Assert.That(own.Result, Is.EqualTo(WGPersonalFileResult.Done));
        Assert.That(own.File!.Matches(Written()), "The player got something else than what they wrote.");

        // And sends a changed one. The character itself is saved again without touching it.
        var changed = Written();
        changed.Texts[WGFileKind.Medical] = "changed";
        await pair.Client.WaitPost(() => pair.Client.System<Content.Client._WG.PersonalFiles.WGPersonalFileSystem>().Save(Slot, Name, changed));
        await Stored(pair, Slot, file => file.File?.Medical == "changed");
        await SaveCharacter(pair, Slot, Character("Ines Vane"));
        await Stored(pair, Slot, file => file.File?.Medical == "changed" && file.Name == "Ines Vane");

        Assert.That((await OwnFile(pair, -1)).Result, Is.EqualTo(WGPersonalFileResult.NotFound), "A slot that can't exist was answered.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ANewCharactersFileWaitsForTheCharacterAndGoesWithThem()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var slot = await FreeSlot(pair);
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var user = pair.Player!.UserId;

        await SaveFile(pair, slot, Name, Written());
        await pair.RunTicksSync(5);
        Assert.That(await db.GetPersonalFileAsync(user.UserId, slot), Is.Null, "A file was saved without a character.");
        Assert.That((await OwnFile(pair, slot)).File!.Matches(Written()), "The player doesn't see the file that waits.");

        await SaveCharacter(pair, slot, Character());
        var stored = await Stored(pair, slot, file => file.File != null);
        Assert.That(WGPersonalFileRows.FromRow(stored.File).Matches(Written()), "The file that waited was lost or changed.");

        var entry = await db.AddPersonalFileEntryAsync(Entry(stored.ProfileId, "a note"));
        await db.SaveCharacterSlotAsync(user, null, slot);
        Assert.That(await db.SetPersonalFileEntryStateAsync(entry, WGFileEntryState.Kept), Is.Null, "The entry outlived its character.");

        await db.SaveCharacterSlotAsync(user, Character("Somebody Else"), slot);
        var next = await db.GetPersonalFileAsync(user.UserId, slot);
        Assert.That(next!.ProfileId, Is.Not.EqualTo(stored.ProfileId), "The next character took over the row of the one before.");
        Assert.That(next.File, Is.Null, "The next character in the slot got the file of the one before.");
        Assert.That(next.Entries, Is.Empty, "The next character in the slot got the entries of the one before.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyOnesOwnCharacters()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        await NewCharacter(pair);
        await SaveFile(pair, Slot, Name, Written());
        var stored = await Stored(pair, Slot, file => file.File != null);
        var entry = await db.AddPersonalFileEntryAsync(Entry(stored.ProfileId, "a note"));

        var stranger = Guid.NewGuid();
        var foreign = WGPersonalFileRows.ToRow(stored.ProfileId, new WGPersonalFileData());
        Assert.That(await db.SavePersonalFileAsync(stranger, foreign), Is.EqualTo(WGPersonalFileResult.NotFound), "Somebody wrote another player's file.");
        Assert.That(await db.DecidePersonalFileEntryAsync(stranger, entry, false, null, DateTime.UtcNow), Is.EqualTo(WGPersonalFileResult.NotFound),
            "Somebody decided on another player's entry.");
        Assert.That(await db.GetPersonalFileAsync(stranger, Slot), Is.Null);
        Assert.That((await Stored(pair, Slot, _ => true)).File!.Medical, Is.EqualTo("medical text"));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EachCardOpensItsOwnSidesFiles()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var map = await pair.CreateTestMap();
        await NewCharacter(pair);
        var written = Written();
        written.Sides = new() { Dynasty, Union, Astraeus, Station };
        await SaveFile(pair, Slot, Name, written);
        await Stored(pair, Slot, file => file.File != null);
        var file = await Arrive(pair, map, "TSF");

        await pair.Server.WaitAssertion(() =>
        {
            var entMan = pair.Server.EntMan;
            var files = entMan.System<WGPersonalFileSystem>();
            Assert.That(file.Home, Is.EqualTo(Federation));
            Assert.That(file.Copies.Keys, Is.EquivalentTo(new[] { Federation, Dynasty, Union, Astraeus, Station }), "The file is held by the wrong sides.");
            Assert.That(file.Copies.Values.Any(copy => copy.Written!.Texts.ContainsKey(WGFileKind.Private)), Is.False, "The round holds the Private part.");

            var everything = pair.Server.ProtoMan.EnumeratePrototypes<AccessLevelPrototype>().Select(level => level.ID).ToArray();
            var ghost = entMan.SpawnAttachedTo("MobObserver", map.GridCoords);
            Levels(entMan, ghost, everything);
            var ai = entMan.SpawnAttachedTo("StationAiBrain", map.GridCoords);
            entMan.EnsureComponent<Content.Shared.Silicons.StationAi.StationAiHeldComponent>(ai);
            Levels(entMan, ai, everything);

            const WGFileKind personnel = WGFileKind.Personnel, medical = WGFileKind.Medical, security = WGFileKind.Security;
            var readers = new (string Who, EntityUid Uid, (ProtoId<WGFileSidePrototype> Side, WGFileKind Kind)[] May)[]
            {
                ("a stranger", Person(entMan, map), []),
                ("a marine", Reader(entMan, map, "Deputy", "Tsfmc", "Brig"), []),
                ("a marine of MARSOC", Reader(entMan, map, "TsfMarsoc", "Tsfmc", "TsfmcArmory"), []),
                ("a marine medic", Reader(entMan, map, "Brigmedic", "Tsfmc"), [(Federation, medical)]),
                ("a forged medic's title", Reader(entMan, map, "Brigmedic", "Maintenance"), []),
                ("a marine officer", Reader(entMan, map, "SeniorOfficer", "Tsfmc", "TsfmcArmory"), [(Federation, security)]),
                ("the Colonel", Reader(entMan, map, "Sheriff", "Tsfmc", "TsfmcColonel"), [(Federation, personnel), (Federation, medical), (Federation, security)]),
                ("a Dynasty medic", Reader(entMan, map, "WGPdvJarrah", "PDV"), [(Dynasty, medical)]),
                ("a Dynasty officer", Reader(entMan, map, "PDVDenasvar", "PDV", "PDVCommand"), [(Dynasty, personnel), (Dynasty, security)]),
                ("a Union commissar", Reader(entMan, map, "USSPCommissar", "USSP", "USSPHigh", "USSPCommand"), [(Union, personnel), (Union, medical), (Union, security)]),
                ("a Union sergeant", Reader(entMan, map, "USSPSergeant", "USSP", "USSPHigh"), [(Union, medical), (Union, security)]),
                ("an Astraeus researcher", Reader(entMan, map, "WGAsfFieldResearcher", "WGAsf", "WGAsfBridge"), [(Astraeus, medical)]),
                ("an Astraeus enforcer", Reader(entMan, map, "WGAsfEnforcer", "WGAsf", "WGAsfBridge", "WGAsfSecurity"), [(Astraeus, security)]),
                ("a station medic", Reader(entMan, map, "MdMedic", "Caelestinus"), [(Station, medical)]),
                ("a Judge", Reader(entMan, map, "SecurityGuard", "Caelestinus", "Mercenary"), [(Station, security)]),
                ("a ghost", ghost, []),
                ("an AI", ai, []),
            };

            Assert.Multiple(() =>
            {
                foreach (var (who, uid, may) in readers)
                {
                    foreach (var side in new[] { Federation, Dynasty, Union, Astraeus, Station })
                    {
                        foreach (var kind in WGPersonalFileRules.Kinds)
                        {
                            var expected = may.Contains((side, kind));
                            Assert.That(files.MayRead(uid, file, kind, side), Is.EqualTo(expected), $"{who}, {kind} at {side.Id}");
                            Assert.That(files.Read(uid, file, kind, side) != null, Is.EqualTo(expected), $"{who} is given {kind} at {side.Id}");
                        }
                    }
                }
            });

            // What the medic gets: the medical part alone, with the lie as it was written.
            var medic = readers.Single(reader => reader.Who == "a marine medic").Uid;
            var view = files.Read(medic, file, medical, Federation)!;
            Assert.That(view.Text, Is.EqualTo("medical text"));
            Assert.That(view.Answers, Is.EqualTo(new[] { new WGFileAnswer(Wishes, "No surgery") }));
            Assert.That(view.Facts.Single(line => line.Fact == WGFileFact.Allergies).Text, Is.EqualTo("None at all"));
            Assert.That(file.Openings.Count(opening => opening.Name == $"Reader {medic.Id}"), Is.EqualTo(1), "Reading twice counts as one opening.");

            // The same card in other hands opens the same file.
            var hands = entMan.System<SharedHandsSystem>();
            var card = hands.EnumerateHeld(medic).Single();
            var thief = readers.Single(reader => reader.Who == "a stranger").Uid;
            Assert.That(hands.TryDrop(medic, card, checkActionBlocker: false), "The medic can't let go of the card.");
            Assert.That(hands.TryPickupAnyHand(thief, card, checkActionBlocker: false), "The thief can't take the card.");
            Assert.That(files.MayRead(thief, file, medical, Federation), "A stolen card opens nothing.");
            Assert.That(files.MayRead(medic, file, medical, Federation), Is.False, "The medic reads without a card.");

            var (facts, answers) = files.CardOf(file);
            Assert.That(facts.Select(line => line.Fact), Is.EqualTo(new[] { WGFileFact.BloodType }), "The emergency card shows more than was ticked.");
            Assert.That(answers.Select(answer => answer.Prompt), Is.EqualTo(new[] { Wishes }));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EntriesAreSignedLimitedAndSavedAtOnce()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await NewCharacter(pair);
        var file = await Arrive(pair, map, "TSF");
        var doctorSession = await server.AddDummySession("doctor");
        var files = server.System<WGPersonalFileSystem>();

        EntityUid medic = default;
        await server.WaitAssertion(() =>
        {
            medic = Reader(server.EntMan, map, "Brigmedic", "Tsfmc");
            server.PlayerMan.SetAttachedEntity(doctorSession, medic);

            Assert.That(files.AddEntry(medic, file, WGFileEntryKind.Charge, Federation, "stole my coat"), Is.EqualTo(WGPersonalFileResult.NoAccess));
            Assert.That(files.AddEntry(medic, file, WGFileEntryKind.MedicalNote, Dynasty, "wrong side"), Is.EqualTo(WGPersonalFileResult.NoAccess));
            Assert.That(files.AddEntry(medic, file, WGFileEntryKind.MedicalNote, Federation, " \n "), Is.EqualTo(WGPersonalFileResult.Empty));
            Assert.That(files.AddEntry(medic, file, WGFileEntryKind.MedicalNote, Federation, new string('a', WGPersonalFileRules.MaxEntryText + 1)),
                Is.EqualTo(WGPersonalFileResult.TooLong));
            Assert.That(files.AddEntry(file.Mob, file, WGFileEntryKind.MedicalNote, Federation, "I am fine"), Is.EqualTo(WGPersonalFileResult.OwnFile));
            Assert.That(files.MayWrite(medic, file, WGFileEntryKind.MedicalNote, Federation));

            for (var i = 1; i <= WGPersonalFileRules.EntriesInWindow; i++)
            {
                Assert.That(files.AddEntry(medic, file, WGFileEntryKind.MedicalNote, Federation, $"note {i}"), Is.EqualTo(WGPersonalFileResult.Done));
            }

            Assert.That(files.AddEntry(medic, file, WGFileEntryKind.MedicalNote, Federation, "one more"), Is.EqualTo(WGPersonalFileResult.TooFast));

            var entries = files.Read(medic, file, WGFileKind.Medical, Federation)!.Entries;
            Assert.That(entries.Select(entry => entry.Text), Is.EqualTo(new[] { "note 1", "note 2", "note 3" }));
            Assert.That(entries[0].AuthorName, Is.EqualTo($"Reader {medic.Id}"), "An entry isn't signed with the card.");
            Assert.That(entries[0].Date.Year, Is.EqualTo(2139), "An entry isn't dated by its side's calendar.");
        });

        // Nothing waits for the round's end.
        var stored = await Stored(pair, Slot, saved => saved.Entries.Count == 3);
        Assert.That(stored.Entries.Select(entry => entry.State), Is.All.EqualTo((int) WGFileEntryState.Undecided));
        Assert.That(stored.Entries[0].AuthorUserId, Is.EqualTo(doctorSession.UserId.UserId), "Staff can't tell who wrote it.");

        // While the round runs its player isn't told, and can't take one out.
        var db = server.ResolveDependency<IServerDbManager>();
        var first = stored.Entries[0];
        Assert.That(await db.DecidePersonalFileEntryAsync(pair.Player!.UserId.UserId, first.Id, false, first.RoundId, DateTime.UtcNow),
            Is.EqualTo(WGPersonalFileResult.NotFound), "An entry of the running round was dropped.");

        // Staff take one out, and it is gone from the round as well.
        await Until(pair, () => Task.FromResult(file.Copies[Federation].Entries.All(entry => entry.Id != 0)), "the entries to get their numbers");
        Assert.That(await Run(pair, () => files.StaffSetEntryAsync(first.Id, true, "test")));
        await server.WaitAssertion(() => Assert.That(file.Copies[Federation].Entries.Select(entry => entry.Text), Is.EqualTo(new[] { "note 2", "note 3" })));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OneFileTakesOnlySoMuchInARound()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await NewCharacter(pair);
        var file = await Arrive(pair, map, "TSF");
        await server.WaitAssertion(() =>
        {
            var files = server.System<WGPersonalFileSystem>();
            var medic = Reader(server.EntMan, map, "Brigmedic", "Tsfmc");
            for (var i = 0; i < WGPersonalFileRules.MaxEntriesInRound; i++)
            {
                Assert.That(files.AddEntry(medic, file, WGFileEntryKind.MedicalNote, Federation, $"note {i}"), Is.EqualTo(WGPersonalFileResult.Done));
            }

            Assert.That(files.AddEntry(medic, file, WGFileEntryKind.MedicalNote, Federation, "one more"), Is.EqualTo(WGPersonalFileResult.Full));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A file parked for a character whose name doesn't fit isn't a way around the lock.</summary>
    [Test]
    public async Task ALockHoldsForAFileThatWaits()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var files = pair.Server.System<WGPersonalFileSystem>();
        var map = await pair.CreateTestMap();
        await NewCharacter(pair);
        await Run(pair, async () =>
        {
            await files.StaffLockAsync(pair.Player!.UserId, true, "test");
            return true;
        });
        await SaveFile(pair, Slot, "Another Name", Written());
        var file = await Arrive(pair, map, "TSF");
        Assert.That(file.Copies[Federation].Written!.Texts, Is.Empty, "A locked player's text reached the round.");

        // The character's next save has another try at the file, and is refused.
        await SaveCharacter(pair, Slot, Character());
        Assert.That((await OwnFile(pair, Slot)).File!.Texts, Is.Empty, "The file still waits.");
        Assert.That((await Stored(pair, Slot, _ => true)).File, Is.Null, "A locked player's file was written.");
        await Run(pair, async () =>
        {
            await files.StaffLockAsync(pair.Player!.UserId, false, "test");
            return true;
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task APlayerDecidesInTheNextLobby()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var db = server.ResolveDependency<IServerDbManager>();
        var files = server.System<WGPersonalFileSystem>();
        var map = await pair.CreateTestMap();
        await NewCharacter(pair);
        var profile = (await Stored(pair, Slot, _ => true)).ProfileId;

        // Written in a round this player had left before its end.
        var note = await db.AddPersonalFileEntryAsync(Entry(profile, "a note"));
        var charge = await db.AddPersonalFileEntryAsync(Entry(profile, "a charge", WGFileEntryKind.Charge));
        var old = await db.AddPersonalFileEntryAsync(Entry(profile, "too old", days: 15));
        var forged = Entry(profile, "forged");
        forged.Forged = true;
        await db.AddPersonalFileEntryAsync(forged);

        var own = await OwnFile(pair, Slot);
        Assert.That(own.Entries.Select(entry => entry.Text), Is.EqualTo(new[] { "a note", "a charge" }), "The list isn't what is left to decide on.");
        Assert.That(await db.SetPersonalFileEntryStateAsync(old, WGFileEntryState.Undecided), Is.Null, "Reading the file left an expired entry in the table.");

        Task<WGPersonalFileResult> Decide(int id, bool keep) => Run(pair, () => files.DecideAsync(pair.Player!.UserId, id, keep));

        old = await db.AddPersonalFileEntryAsync(Entry(profile, "too old as well", days: 15));
        Assert.That(await Decide(old, true), Is.EqualTo(WGPersonalFileResult.NotFound), "An expired entry can be kept.");
        Assert.That(await db.SetPersonalFileEntryStateAsync(old, WGFileEntryState.Undecided), Is.Null, "Deciding left an expired entry in the table.");

        Assert.That(await Decide(note, true), Is.EqualTo(WGPersonalFileResult.Done));
        Assert.That(await Decide(charge, false), Is.EqualTo(WGPersonalFileResult.Done));
        Assert.That(await Decide(charge, true), Is.EqualTo(WGPersonalFileResult.NotFound), "A dropped entry came back.");
        Assert.That(await Decide(forged.Id, true), Is.EqualTo(WGPersonalFileResult.NotFound), "A forged entry can be kept.");
        own = await OwnFile(pair, Slot);
        Assert.That(own.Entries.Select(entry => (entry.Text, entry.State)), Is.EqualTo(new[] { ("a note", WGFileEntryState.Kept) }));

        // Next round others read the kept one, and only that.
        var file = await Arrive(pair, map, "TSF");
        await server.WaitAssertion(() =>
            Assert.That(file.Copies[Federation].Entries.Select(entry => entry.Text), Is.EqualTo(new[] { "a note" })));

        for (var i = 1; i < WGPersonalFileRules.MaxKept; i++)
        {
            var kept = Entry(profile, $"kept {i}");
            kept.State = (int) WGFileEntryState.Kept;
            await db.AddPersonalFileEntryAsync(kept);
        }

        var extra = await db.AddPersonalFileEntryAsync(Entry(profile, "one too many"));
        Assert.That(await Decide(extra, true), Is.EqualTo(WGPersonalFileResult.Full));
        Assert.That(await Decide(note, false), Is.EqualTo(WGPersonalFileResult.Done), "A kept entry can't be dropped any more.");
        Assert.That(await Decide(extra, true), Is.EqualTo(WGPersonalFileResult.Done), "There is room again.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ADisguiseHoldsAndTheUndergroundPassForVagrants()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await NewCharacter(pair);
        var file = await Arrive(pair, map, "WGUnderground");

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var files = entMan.System<WGPersonalFileSystem>();
            Assert.That(file.Home, Is.EqualTo(Station), "An Underground member isn't filed with the Vagrants.");
            Assert.That(file.Public.Title, Is.EqualTo(Loc.GetString("wg-file-unknown-title")), "The register gives away a covert job.");
            Assert.That(files.People().Select(entry => entry.Name), Does.Contain(Name));

            // Passing for somebody else changes neither the register nor whose file the body has.
            entMan.System<MetaDataSystem>().SetEntityName(file.Mob, "Somebody Else");
            Assert.That(files.People().Select(entry => entry.Name), Does.Not.Contain("Somebody Else"));
            Assert.That(files.FilesNamed("Somebody Else"), Is.Empty);
            Assert.That(files.FilesNamed(Name), Is.EqualTo(new[] { file }));
            Assert.That(files.TryGetFile(file.Mob, out var found) && found == file, "The body lost its file.");
        });

        // The game's own arrival finds the same file again, and a second one doesn't make a second person.
        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var files = entMan.System<WGPersonalFileSystem>();
            var body = Person(entMan, map);
            entMan.System<MetaDataSystem>().SetEntityName(body, Name);
            entMan.EventBus.RaiseLocalEvent(body, Arrival(entMan, pair, body), true);
            Assert.That(files.TryGetFile(body, out var again) && again == file, "Arriving twice made two people.");
            Assert.That(files.FilesNamed(Name), Has.Count.EqualTo(1));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StaffReadRemoveAndLock()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var files = pair.Server.System<WGPersonalFileSystem>();
        var user = pair.Player!.UserId;
        await NewCharacter(pair);
        await SaveFile(pair, Slot, Name, Written());
        var profile = (await Stored(pair, Slot, file => file.File != null)).ProfileId;

        var seen = (await Run(pair, () => files.StaffFilesAsync(user))).Single(file => file.ProfileId == profile);
        Assert.That(seen.File.Texts.Keys, Is.EquivalentTo(new[] { WGFileKind.Personnel, WGFileKind.Medical, WGFileKind.Security }), "Staff don't get the parts they may read.");
        Assert.That(seen.PrivateHidden, "Staff aren't told that there is a Private part.");
        Assert.That(await Run(pair, () => files.StaffRemoveTextAsync(user, profile, WGFileTextRef.Of(WGFileKind.Private), "test")), Is.False);

        await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(WGPersonalFileCVars.StaffPrivate, true));
        seen = (await Run(pair, () => files.StaffFilesAsync(user))).Single(file => file.ProfileId == profile);
        Assert.That(seen.File.Texts[WGFileKind.Private], Is.EqualTo("private text"), "The switch doesn't show staff the Private part.");
        Assert.That(seen.PrivateHidden, Is.False);

        Assert.That(await Run(pair, () => files.StaffRemoveTextAsync(user, profile, WGFileTextRef.Of(WGFileKind.Medical), "test")));
        Assert.That(await Run(pair, () => files.StaffRemoveTextAsync(user, profile, WGFileTextRef.Of(Birthplace), "test")));
        Assert.That(await Run(pair, () => files.StaffRemoveTextAsync(user, profile, WGFileTextRef.Of(Birthplace), "test")), Is.False, "It was gone already.");
        var left = WGPersonalFileRows.FromRow((await Stored(pair, Slot, _ => true)).File);
        Assert.That(left.Texts.ContainsKey(WGFileKind.Medical), Is.False);
        Assert.That(left.Answers.Keys, Is.EqualTo(new[] { Wishes }));

        await Run(pair, async () =>
        {
            await files.StaffLockAsync(user, true, "test");
            return true;
        });
        Assert.That((await OwnFile(pair, Slot)).Locked, "The player isn't told of the lock.");
        await SaveFile(pair, Slot, Name, Written());

        // The player's work is done in order, so an answer to this comes after the save was dealt with.
        await OwnFile(pair, Slot);
        Assert.That((await Stored(pair, Slot, _ => true)).File!.Medical, Is.Empty, "A locked file was written.");

        // Neither a new character nor deleting the old one is a way around it.
        await pair.Server.ResolveDependency<IServerDbManager>().SaveCharacterSlotAsync(user, null, Slot);
        var slot = await FreeSlot(pair);
        await SaveCharacter(pair, slot, Character("Fresh Start"));
        await SaveFile(pair, slot, "Fresh Start", Written());
        await OwnFile(pair, slot);
        Assert.That((await Stored(pair, slot, _ => true)).File, Is.Null, "A locked player wrote a file for a new character.");

        await Run(pair, async () =>
        {
            await files.StaffLockAsync(user, false, "test");
            return true;
        });
        await SaveFile(pair, slot, "Fresh Start", Written());
        await Stored(pair, slot, file => file.File?.Medical == "medical text");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnExportCarriesTheFile()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Server.WaitAssertion(() =>
        {
            var humanoids = pair.Server.System<SharedHumanoidAppearanceSystem>();
            var profile = Character();
            Assert.That(Import(humanoids, pair, profile, Written())!.Matches(Written()), "The file changed on its way through an export.");
            Assert.That(Import(humanoids, pair, profile, null), Is.Null, "An export without a file came back with one.");

            // One edited by hand is held to the same rules.
            var edited = Written();
            edited.Texts[WGFileKind.Medical] = "[tex path=\"/x.png\"]";
            edited.Sides.Add("WGPersonalFileTestNoSuchSide");
            var clean = Import(humanoids, pair, profile, edited)!;
            Assert.That(clean.Texts[WGFileKind.Medical], Does.StartWith("\\["));
            Assert.That(clean.Sides, Is.EquivalentTo(new[] { Dynasty }));
        });
        await pair.CleanReturnAsync();
    }

    private static WGPersonalFileData? Import(SharedHumanoidAppearanceSystem humanoids, TestPair pair, HumanoidCharacterProfile profile, WGPersonalFileData? file)
    {
        using var stream = new MemoryStream();
        using (var writer = new StreamWriter(stream, leaveOpen: true))
        {
            humanoids.ToDataNode(profile, file).Write(writer);
        }

        stream.Position = 0;
        var imported = humanoids.FromStream(stream, pair.Player!, out var read);
        Assert.That(imported.Name, Is.EqualTo(profile.Name));
        return read;
    }

    private static WolfgatePersonalFileEntry Entry(int profile, string text, WGFileEntryKind kind = WGFileEntryKind.MedicalNote, int days = 1)
    {
        return new WolfgatePersonalFileEntry
        {
            ProfileId = profile,
            RoundId = -1,
            Kind = (int) kind,
            Side = Federation,
            Text = text,
            AuthorName = "Dr. Osei",
            AuthorTitle = "Corpsman",
            Time = DateTime.UtcNow.AddDays(-days),
        };
    }
}
