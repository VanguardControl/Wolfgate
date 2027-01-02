#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.PersonalFiles;
using Content.Shared._WG.PersonalFiles;
using Content.Shared._WG.ChatFormatting;
using Content.Shared.Access;
using Content.Shared.Roles;
using NUnit.Framework;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Utility;

namespace Content.Tests._WG.PersonalFiles;

/// <summary>What a file may hold, how it states the facts, whose card opens it, and how it is stored.</summary>
[TestFixture]
[TestOf(typeof(WGPersonalFileRules))]
public sealed class WGPersonalFileRulesTest : ContentUnitTest
{
    private const int Max = 100;

    private const string Prototypes = @"
- type: wgFilePrompt
  id: WGTestFileBirthplace
  file: Personnel
  label: wg-test
  maxLength: 20

- type: wgFilePrompt
  id: WGTestFileLanguages
  file: Personnel
  label: wg-test
  languages: true
  suggestions:
  - texts: [ wg-test-anybody ]

- type: wgFilePrompt
  id: WGTestFileSecret
  file: Private
  label: wg-test

- type: wgFilePrompt
  id: WGTestFileWishes
  file: Medical
  label: wg-test
  card: true
  suggestions:
  - texts: [ wg-test-anybody, wg-test-shared ]
  - sides: [ WGTestFileSideMarines ]
    texts: [ wg-test-marine ]
  - vagrants: true
    texts: [ wg-test-vagrant ]
  - species: [ Vox, Avali ]
    texts: [ wg-test-vox, wg-test-shared ]

- type: wgFileSide
  id: WGTestFileSideMarines
  name: wg-test
  reckoning: WGTestReckoning
  companies: [ WGTestMarines ]
  letter: M
  crew: [ WGTestCrew ]
  doctors:
    jobs: [ WGTestMedic ]
  officers:
    levels: [ [ WGTestCrew, WGTestArmed ], [ WGTestCaptain ] ]
  heads:
    levels: [ [ WGTestCaptain ] ]

- type: wgFileSide
  id: WGTestFileSideStation
  name: wg-test
  reckoning: WGTestReckoning
  letter: S
  fallback: true
  unfiled: [ WGTestVipers ]
";

    private IPrototypeManager _proto = default!;

    [OneTimeSetUp]
    public void OneTimeSetup()
    {
        IoCManager.Resolve<ISerializationManager>().Initialize();
        _proto = IoCManager.Resolve<IPrototypeManager>();
        _proto.Initialize();
        _proto.LoadString(Prototypes);
        _proto.ResolveResults();
    }

    private static WGPersonalFileData Full()
    {
        return new WGPersonalFileData
        {
            Texts = new() { [WGFileKind.Medical] = "+Left arm+ broken twice.\nNever set right.", [WGFileKind.Private] = "It was me." },
            Answers = new() { ["WGTestFileBirthplace"] = "Vetrograd", ["WGTestFileWishes"] = "No blood of others" },
            Facts = new()
            {
                [WGFileFact.Allergies] = new WGFactLine(WGFactStatement.LeftOut, string.Empty),
                [WGFileFact.Augments] = new WGFactLine(WGFactStatement.False, "None"),
            },
            Sides = new() { "WGTestFileSideStation" },
            CardFacts = new() { WGFileFact.BloodType, WGFileFact.Allergies, WGFileFact.Augments },
            CardPrompts = new() { "WGTestFileWishes" },
        };
    }

    private WGPersonalFileData Clean(WGPersonalFileData? file) => WGPersonalFileRules.Clean(file, _proto, Max);

    [Test]
    public void AProperFileStaysAsItIs()
    {
        var file = Full();
        Assert.That(Clean(file).Matches(file), Is.True, "A file with nothing wrong was changed.");
        Assert.That(Clean(new WGPersonalFileData()).Matches(new WGPersonalFileData()), Is.True, "An untouched file was changed.");
        Assert.That(Clean(null).Matches(new WGPersonalFileData()), Is.True, "No file at all should become an untouched one.");
    }

    [Test]
    public void OnlyTheBloodTypeIsOnTheCardAtFirst()
    {
        var file = new WGPersonalFileData();
        Assert.That(file.CardFacts, Is.EquivalentTo(new[] { WGFileFact.BloodType }));
        Assert.That(file.CardPrompts, Is.Empty);
    }

    [Test]
    public void WhatIsUnknownOrTooLongGoes()
    {
        var file = Full();
        file.Texts[WGFileKind.Security] = new string('a', Max + 50);
        file.Texts[(WGFileKind) 77] = "no such part";
        file.Answers["WGTestFileBirthplace"] = new string('b', 50);
        file.Answers["WGTestFileGone"] = "an answer to nothing";
        file.Answers[default] = "an answer without a prompt";
        file.Facts[WGFileFact.Biotype] = new WGFactLine(WGFactStatement.False, "  ");
        file.Facts[WGFileFact.Traits] = new WGFactLine((WGFactStatement) 9, "x");
        file.Facts[WGFileFact.BloodType] = new WGFactLine(WGFactStatement.False, new string('c', 5000));
        file.Sides.Add("WGTestFileSideGone");
        file.CardPrompts.Add("WGTestFileBirthplace");
        file.CardFacts.Add((WGFileFact) 42);
        file.CardFacts.Add(WGFileFact.Traits);

        var clean = Clean(file);
        Assert.Multiple(() =>
        {
            Assert.That(clean.Texts[WGFileKind.Security], Has.Length.EqualTo(Max), "The free text goes past the limit.");
            Assert.That(clean.Texts, Has.Count.EqualTo(3), "A part that doesn't exist was kept.");
            Assert.That(clean.Answers["WGTestFileBirthplace"], Has.Length.EqualTo(20), "An answer goes past its prompt's limit.");
            Assert.That(clean.Answers, Has.Count.EqualTo(2), "An answer without a prompt was kept.");
            Assert.That(clean.Stated(WGFileFact.Biotype).Statement, Is.EqualTo(WGFactStatement.LeftOut), "A false fact without words says nothing.");
            Assert.That(clean.Facts.ContainsKey(WGFileFact.Traits), Is.False, "A statement that doesn't exist was kept.");
            Assert.That(clean.Facts[WGFileFact.BloodType].Words, Has.Length.EqualTo(WGPersonalFileRules.MaxFactWords));
            Assert.That(clean.Sides.Select(side => side.Id), Is.EqualTo(new[] { "WGTestFileSideStation" }), "An unknown side was kept.");
            Assert.That(clean.CardPrompts.Select(prompt => prompt.Id), Is.EqualTo(new[] { "WGTestFileWishes" }), "An answer not meant for the card is on it.");
            Assert.That(clean.CardFacts, Has.Count.EqualTo(3), "A fact that isn't for the card is on it.");
        });
    }

    [Test]
    public void ACraftedFileWithNothingInItIsHarmless()
    {
        var file = new WGPersonalFileData { Texts = null!, Answers = null!, Facts = null!, Sides = null!, CardFacts = null!, CardPrompts = null! };
        var clean = Clean(file);
        Assert.That(clean.Texts, Is.Empty);
        Assert.That(clean.CardFacts, Is.Empty);

        file = new WGPersonalFileData { Texts = new() { [WGFileKind.Medical] = null! }, Facts = new() { [WGFileFact.Traits] = new WGFactLine(WGFactStatement.False, null!) } };
        clean = Clean(file);
        Assert.That(clean.Texts, Is.Empty);
        Assert.That(clean.Stated(WGFileFact.Traits), Is.EqualTo(new WGFactLine(WGFactStatement.LeftOut, string.Empty)));
    }

    [TestCase("plain text", "plain text")]
    [TestCase("  trimmed  ", "trimmed")]
    [TestCase("[color=red]red[/color] and +bold+", "[color=red]red[/color] and +bold+")]
    [TestCase("the name is [REDACTED]", "the name is [REDACTED]")]
    [TestCase("see https://example.com/a?b=c now", "see  now")]
    [TestCase("WWW.example.com", "")]
    [TestCase("and/or 3:1", "and/or 3:1")]
    public void TextIsCleaned(string typed, string expected)
    {
        var clean = WGPersonalFileRules.CleanText(typed, 200, false);
        Assert.That(clean, Is.EqualTo(expected));
        Assert.That(WGPersonalFileRules.CleanText(clean, 200, false), Is.EqualTo(clean), "Cleaning clean text changed it.");
    }

    [Test]
    public void WhatCannotBePrintedGoes()
    {
        Assert.That(WGPersonalFileRules.CleanText("a\u0000b\u0007c\u202Ed", 50, true), Is.EqualTo("abcd"), "A control character, or a mark that turns the text around, was kept.");
        Assert.That(WGPersonalFileRules.CleanText("\ud83d alone \ude00", 50, true), Is.EqualTo("alone"), "The database can't store half a character.");
        Assert.That(WGPersonalFileRules.CleanText("\ud83d\ude00 whole", 50, true), Is.EqualTo("\ud83d\ude00 whole"));
    }

    [Test]
    public void LinesStayOnlyWhereThereMayBeSome()
    {
        Assert.That(WGPersonalFileRules.CleanText("one\r\ntwo", 50, true), Is.EqualTo("one\ntwo"));
        Assert.That(WGPersonalFileRules.CleanText("one\r\ntwo", 50, false), Is.EqualTo("one two"));
    }

    /// <summary>Whatever a player types, the only markup that comes out is the chat's, and the rest is there to read.</summary>
    [TestCase("[tex path=\"/x.png\"]", "[tex path=\"/x.png\"]")]
    [TestCase("[cmdlink=\"Click\" command=\"quit\"]", "[cmdlink=\"Click\" command=\"quit\"]")]
    [TestCase("[ / cmdlink=\"x\"]", "[ / cmdlink=\"x\"]")]
    [TestCase("[color=red]left open", "left open")]
    [TestCase("[color=red [img]", "[color=red [img]")]
    [TestCase("[[tex path=\"/x.png\"]]", "[[tex path=\"/x.png\"]]")]
    [TestCase("[color=red][[/color]tex path=\"/x.png\"]", "[tex path=\"/x.png\"]")]
    [TestCase("[te[color=red]x path=\"/x.png\"][/color]", "[tex path=\"/x.png\"]")]
    [TestCase("[+tex+ path=\"/x.png\"]", "[tex path=\"/x.png\"]")]
    [TestCase("+a [tex path=\"/x.png\"] b+", "a [tex path=\"/x.png\"] b")]
    [TestCase("[bold]paper's own[/bold]", "[bold]paper's own[/bold]")]
    [TestCase("[wgstyle=\"x\"]the drawing tag[/wgstyle]", "[wgstyle=\"x\"]the drawing tag[/wgstyle]")]
    public void NothingButTheChatsFormattingIsDrawn(string typed, string shown)
    {
        var markup = WGFileText.Markup(typed);
        var tags = FormattedMessage.FromMarkupPermissive(markup).Nodes.Where(node => node.Name != null).Select(node => node.Name).Distinct();
        Assert.That(tags, Is.SubsetOf(WGFileText.Tags), "A tag got into the markup.");
        Assert.That(FormattedMessage.RemoveMarkupPermissive(markup), Is.EqualTo(shown), "Something typed was swallowed.");
        Assert.That(WGFileText.Message(typed).Nodes.Where(node => node.Name != null).Select(node => node.Name).Distinct(), Is.SubsetOf(WGFileText.Tags));

        var plain = FormattedMessage.FromMarkupPermissive(WGFileText.Plain(typed));
        Assert.That(plain.Nodes.All(node => node.Name == null), "Plain text has a tag in it.");
        Assert.That(FormattedMessage.RemoveMarkupPermissive(WGFileText.Plain(typed)), Is.EqualTo(typed));
    }

    [Test]
    public void LinesStayLines()
    {
        var shown = FormattedMessage.RemoveMarkupPermissive(WGFileText.Markup("one\n[color=red]two\nthree[/color]"));
        Assert.That(shown.Split('\n'), Is.EqualTo(new[] { "one", "two", "three" }));
    }

    /// <summary>As in the chat, a stretch can go on in the next line.</summary>
    [Test]
    public void FormattingGoesOnInTheNextLine()
    {
        Assert.That(WGFileText.Markup("+one\ntwo+"), Is.EqualTo("[bold]one\ntwo[/bold]"));
        Assert.That(FormattedMessage.RemoveMarkupPermissive(WGFileText.Markup("[color=red]+one\ntwo+[/color]")), Is.EqualTo("one\ntwo"));
    }

    [Test]
    public void AnUntouchedFileSaysWhatHelpsADoctor()
    {
        var truths = WGPersonalFileRules.Facts.ToDictionary(fact => fact, fact => "true");
        Assert.That(WGPersonalFileFacts.Lines(new WGPersonalFileData(), truths).Select(line => line.Fact),
            Is.EqualTo(new[] { WGFileFact.BloodType, WGFileFact.Allergies, WGFileFact.Augments }));
    }

    [Test]
    public void AnUndecidedEntryExpiresAfterTwoWeeks()
    {
        var written = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.Multiple(() =>
        {
            Assert.That(WGPersonalFileRules.Expired(WGFileEntryState.Undecided, written, written.AddDays(14)), Is.False);
            Assert.That(WGPersonalFileRules.Expired(WGFileEntryState.Undecided, written, written.AddDays(14.1)), Is.True);
            Assert.That(WGPersonalFileRules.Expired(WGFileEntryState.Kept, written, written.AddDays(400)), Is.False);
        });
    }

    [Test]
    public void ALieLooksLikeTheTruthAndAGapDoesNotShow()
    {
        var truths = WGPersonalFileRules.Facts.ToDictionary(fact => fact, fact => $"true {fact}");
        var file = Full();
        file.State(WGFileFact.Biotype, WGFactStatement.OnFile);
        Assert.That(WGPersonalFileFacts.Lines(file, truths), Is.EqualTo(new[]
        {
            new WGFileFactLine(WGFileFact.BloodType, "true BloodType"),
            new WGFileFactLine(WGFileFact.Augments, "None"),
            new WGFileFactLine(WGFileFact.Biotype, "true Biotype"),
        }));
        Assert.That(WGPersonalFileFacts.CardLines(file, truths).Select(line => line.Fact), Is.EqualTo(new[] { WGFileFact.BloodType, WGFileFact.Augments }),
            "The card shows what is ticked, and nothing the file leaves out.");
    }

    [Test]
    public void ACardSaysWhoSomebodyIs()
    {
        var side = _proto.Index<WGFileSidePrototype>("WGTestFileSideMarines");
        List<WGFileRole> Roles(string? job, params string[] tags)
        {
            var levels = new HashSet<ProtoId<AccessLevelPrototype>>(tags.Select(tag => new ProtoId<AccessLevelPrototype>(tag)));
            return side.RolesOf(levels, job == null ? Array.Empty<ProtoId<JobPrototype>>() : new[] { new ProtoId<JobPrototype>("WGTestNamesake"), new ProtoId<JobPrototype>(job) });
        }

        Assert.Multiple(() =>
        {
            Assert.That(Roles(null, "WGTestCaptain"), Is.EqualTo(new[] { WGFileRole.Officer, WGFileRole.Head }));
            Assert.That(Roles("WGTestMedic", "WGTestCrew"), Is.EqualTo(new[] { WGFileRole.Doctor }));
            Assert.That(Roles("WGTestMedic"), Is.Empty, "A title without the side's access counts.");
            Assert.That(Roles(null, "WGTestCrew"), Is.Empty, "Half of a set counts.");
            Assert.That(Roles(null, "WGTestCrew", "WGTestArmed"), Is.EqualTo(new[] { WGFileRole.Officer }));
        });
    }

    [TestCase(WGFileRole.Stranger, WGFileReading.No, WGFileReading.No, WGFileReading.No)]
    [TestCase(WGFileRole.Doctor, WGFileReading.No, WGFileReading.Yes, WGFileReading.No)]
    [TestCase(WGFileRole.Officer, WGFileReading.Yes, WGFileReading.No, WGFileReading.Yes)]
    [TestCase(WGFileRole.Head, WGFileReading.Yes, WGFileReading.No, WGFileReading.Yes)]
    [TestCase(WGFileRole.Pardoner, WGFileReading.No, WGFileReading.No, WGFileReading.ChargesOnly)]
    [TestCase(WGFileRole.CompanyOfficer, WGFileReading.Ask, WGFileReading.No, WGFileReading.No)]
    [TestCase(WGFileRole.ShipAi, WGFileReading.Yes, WGFileReading.Yes, WGFileReading.Yes)]
    [TestCase(WGFileRole.CyborgDoctor, WGFileReading.No, WGFileReading.Yes, WGFileReading.No)]
    [TestCase(WGFileRole.Chaplain, WGFileReading.Ask, WGFileReading.No, WGFileReading.No)]
    [TestCase(WGFileRole.Mentor, WGFileReading.Yes, WGFileReading.Yes, WGFileReading.Yes)]
    [TestCase(WGFileRole.Ghost, WGFileReading.Yes, WGFileReading.Yes, WGFileReading.Yes)]
    public void EachRoleReadsWhatTheOwnerPicked(WGFileRole role, WGFileReading personnel, WGFileReading medical, WGFileReading security)
    {
        Assert.That(WGFileReaders.Reading(role, WGFileKind.Personnel), Is.EqualTo(personnel));
        Assert.That(WGFileReaders.Reading(role, WGFileKind.Medical), Is.EqualTo(medical));
        Assert.That(WGFileReaders.Reading(role, WGFileKind.Security), Is.EqualTo(security));
        Assert.That(WGFileReaders.Reading(role, WGFileKind.Private), Is.EqualTo(WGFileReading.No), "Somebody can read the Private part.");
    }

    [Test]
    public void ChargesOnlyMeansNothingElse()
    {
        var subject = new WGFileSubject { Public = new WGPublicEntry(1, "A Name", "", "", new()) };
        var entries = new List<WGFileEntryView>
        {
            new(1, WGFileEntryKind.Charge, "WGTestFileSideMarines", "a charge", "", "", default, WGFileEntryState.Kept),
            new(2, WGFileEntryKind.Remark, "WGTestFileSideMarines", "a remark", "", "", default, WGFileEntryState.Kept),
        };
        var file = Full();
        file.Texts[WGFileKind.Security] = "text";
        var view = WGFileViews.Build(subject, file, WGFileKind.Security, "WGTestFileSideMarines", WGFileReading.ChargesOnly, entries, _proto);
        Assert.That(view.Text, Is.Empty);
        Assert.That(view.Entries.Select(entry => entry.Text), Is.EqualTo(new[] { "a charge" }));
        Assert.That(view.FileNumber, Does.Match("^M-\\d{4}$"));
        Assert.That(WGFileViews.Number("a name ", "WGTestFileSideMarines", _proto), Is.EqualTo(view.FileNumber), "The number changes with how the name is written.");
    }

    [Test]
    public void AlmostEverybodyIsFiledSomewhere()
    {
        Assert.That(WGFileSidePrototype.For("WGTestMarines", _proto)?.ID, Is.EqualTo("WGTestFileSideMarines"));
        Assert.That(WGFileSidePrototype.For("None", _proto)?.ID, Is.EqualTo("WGTestFileSideStation"));
        Assert.That(WGFileSidePrototype.For(null, _proto)?.ID, Is.EqualTo("WGTestFileSideStation"));
        Assert.That(WGFileSidePrototype.For("WGTestVipers", _proto), Is.Null);
        Assert.That(WGFileSidePrototype.Listing("None", _proto), Is.Null);
    }

    [Test]
    public void AnOldSideKeepsItsCopy()
    {
        var marines = new ProtoId<WGFileSidePrototype>("WGTestFileSideMarines");
        var station = new ProtoId<WGFileSidePrototype>("WGTestFileSideStation");
        Assert.That(WGFileSubject.Holders(station, new HashSet<ProtoId<WGFileSidePrototype>>(), new[] { marines }, _proto), Is.EquivalentTo(new[] { marines, station }));
        Assert.That(WGFileSubject.Holders(null, new[] { marines }, new[] { marines }, _proto), Is.EqualTo(new[] { marines }));
    }

    [Test]
    public void SuggestionsFitSpeciesAndSide()
    {
        var wishes = _proto.Index<WGFilePromptPrototype>("WGTestFileWishes");
        Assert.That(wishes.SuggestionsFor(WGFileBackground.Of("Vox", "WGTestMarines", _proto)),
            Is.EqualTo(new[] { "wg-test-vox", "wg-test-shared", "wg-test-marine", "wg-test-anybody" }), "The closest should come first, and each once.");
        Assert.That(wishes.SuggestionsFor(WGFileBackground.Of("Human", "None", _proto)), Is.EqualTo(new[] { "wg-test-vagrant", "wg-test-anybody", "wg-test-shared" }));
        Assert.That(wishes.SuggestionsFor(WGFileBackground.Of("Human", "WGTestVipers", _proto)), Is.EqualTo(new[] { "wg-test-anybody", "wg-test-shared" }));
    }

    [Test]
    public void FillInLeavesThePlayersWordsAlone()
    {
        var random = new RobustRandom();
        random.SetSeed(1977);
        var prompts = _proto.EnumeratePrototypes<WGFilePromptPrototype>().ToList();
        var background = WGFileBackground.Of("Human", "None", _proto);
        var file = new WGPersonalFileData { Answers = new() { ["WGTestFileBirthplace"] = "mine" } };
        var filler = new WGFileFiller();
        Assert.That(filler.Fill(file, prompts, background, random), Is.True);
        Assert.That(file.Answers["WGTestFileBirthplace"], Is.EqualTo("mine"));
        Assert.That(file.Answers.ContainsKey("WGTestFileLanguages"), Is.False, "The languages fill themselves in.");

        var first = file.Answers["WGTestFileWishes"];
        Assert.That(filler.Fill(file, prompts, background, random), Is.True);
        Assert.That(file.Answers["WGTestFileWishes"], Is.Not.EqualTo(first), "Pressing it again gives another suggestion.");

        file.Answers["WGTestFileWishes"] = "changed by hand";
        Assert.That(filler.Fill(file, prompts, background, random), Is.False);
        Assert.That(file.Answers["WGTestFileWishes"], Is.EqualTo("changed by hand"));
    }

    [Test]
    public void ARowHoldsAllOfAFile()
    {
        var file = Full();
        Assert.That(WGPersonalFileRows.FromRow(WGPersonalFileRows.ToRow(1, file)).Matches(file), Is.True, "The file came back different.");
        Assert.That(WGPersonalFileRows.FromRow(null).Matches(new WGPersonalFileData()), Is.True);

        // An answer survives its prompt in the database, until the player saves the file again.
        file.Answers["WGTestFileGone"] = "still here";
        Assert.That(WGPersonalFileRows.FromRow(WGPersonalFileRows.ToRow(1, file)).Answers, Contains.Key(new ProtoId<WGFilePromptPrototype>("WGTestFileGone")));

        var broken = WGPersonalFileRows.ToRow(1, file);
        broken.Answers = "{";
        broken.Facts = "{\"Shoes\":{\"Statement\":\"False\",\"Words\":\"big\"}}";
        var read = WGPersonalFileRows.FromRow(broken);
        Assert.That(read.Answers, Is.Empty, "What can't be read is empty.");
        Assert.That(read.Facts, Is.Empty, "An unknown fact is left out.");
        Assert.That(read.Texts, Has.Count.EqualTo(2), "The rest is still there.");
    }

    [Test]
    public void TheLogNeverQuotesThePrivatePart()
    {
        var before = Full();
        before.Answers["WGTestFileSecret"] = "old secret";
        before.Answers["WGTestFileGone"] = "old mystery";
        var after = Full();
        after.Texts[WGFileKind.Private] = "It was him.";
        after.Texts[WGFileKind.Medical] = "Healed.";
        after.Answers["WGTestFileSecret"] = "new secret";
        after.CardFacts.Remove(WGFileFact.Augments);

        var changes = WGPersonalFileChanges.Describe(before, after, _proto);
        Assert.That(changes, Is.EquivalentTo(new[]
        {
            $"{WGFileNames.Part(WGFileKind.Medical)}: \"Healed.\"",
            $"{WGFileNames.Part(WGFileKind.Private)}: changed, private",
            "wg-test: changed, private",
            "WGTestFileGone: changed, private",
            $"wg-file-page-emergencycard: \"{WGFileNames.Fact(WGFileFact.BloodType)}, {WGFileNames.Fact(WGFileFact.Allergies)}, wg-test\"",
        }));
        Assert.That(WGPersonalFileChanges.Describe(after, after, _proto), Is.Empty);
    }

    /// <summary>An import replaces the parts it has something in, and nothing else.</summary>
    [Test]
    public void AnImportLeavesWhatItHasNothingOn()
    {
        var imported = Full();
        Assert.That(WGPersonalFileRules.TakePrivate(imported, _proto));
        var existing = new WGPersonalFileData
        {
            Texts = new() { [WGFileKind.Medical] = "old", [WGFileKind.Security] = "charges", [WGFileKind.Private] = "notes" },
            Answers = new() { ["WGTestFileSecret"] = "a secret", ["WGTestFileLanguages"] = "Gutter" },
        };
        var merged = WGPersonalFileRules.Merge(imported, existing, _proto, out var kept);
        Assert.Multiple(() =>
        {
            Assert.That(kept, Is.EqualTo(new[] { WGFileKind.Security, WGFileKind.Private }));
            Assert.That(merged.Texts[WGFileKind.Private], Is.EqualTo("notes"));
            Assert.That(merged.Answers["WGTestFileSecret"], Is.EqualTo("a secret"));
            Assert.That(merged.Texts[WGFileKind.Security], Is.EqualTo("charges"));
            Assert.That(merged.Texts[WGFileKind.Medical], Is.EqualTo(imported.Texts[WGFileKind.Medical]));
            Assert.That(merged.Answers.ContainsKey("WGTestFileLanguages"), Is.False, "A part is a mix of two files.");
            Assert.That(merged.Sides, Is.EquivalentTo(imported.Sides));
        });

        // One with a Private part replaces it. One with nothing at all takes nothing away, the facts included.
        Assert.That(WGPersonalFileRules.Merge(Full(), existing, _proto, out _).Texts[WGFileKind.Private], Is.EqualTo("It was me."));
        var untouched = WGPersonalFileRules.Merge(new WGPersonalFileData(), Full(), _proto, out kept);
        Assert.That(kept, Is.EqualTo(new[] { WGFileKind.Personnel, WGFileKind.Medical, WGFileKind.Private }));
        Assert.That(untouched.Stated(WGFileFact.Augments), Is.EqualTo(new WGFactLine(WGFactStatement.False, "None")));
    }

    [Test]
    public void ThePrivatePartCanBeTakenOutWhole()
    {
        var file = Full();
        file.Answers["WGTestFileSecret"] = "a secret";
        Assert.That(WGPersonalFileRules.TakePrivate(file, _proto), Is.True);
        Assert.That(file.Texts.Keys, Is.EqualTo(new[] { WGFileKind.Medical }));
        Assert.That(file.Answers.Keys.Select(prompt => prompt.Id), Is.EquivalentTo(new[] { "WGTestFileBirthplace", "WGTestFileWishes" }));
        Assert.That(WGPersonalFileRules.TakePrivate(file, _proto), Is.False, "There is nothing private left.");
    }

    [Test]
    public void ThreeAMinute()
    {
        var window = new WGRateWindow<string>(3, TimeSpan.FromMinutes(1));
        for (var i = 0; i < 3; i++)
        {
            Assert.That(window.TryTake("a", TimeSpan.FromSeconds(i)), Is.True);
        }

        Assert.That(window.TryTake("a", TimeSpan.FromSeconds(59)), Is.False);
        Assert.That(window.TryTake("b", TimeSpan.FromSeconds(59)), Is.True, "One player's turns were taken by another.");
        Assert.That(window.TryTake("a", TimeSpan.FromSeconds(60)), Is.True);
        Assert.That(window.TryTake("a", TimeSpan.FromSeconds(60)), Is.False);
    }
}
