using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.Psionics.Response;
using NUnit.Framework;
using Robust.Shared.Random;

namespace Content.Tests._WG.Psionics;

[TestFixture]
public sealed class WGFieldStoriesTest
{
    private static WGFieldStories Read(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return WGFieldStories.Read(stream);
    }

    [Test]
    public void EmptyPoolsKeepBuiltInText()
    {
        var stories = Read("""{"visions":["A single line."]}""");
        Assert.That(stories.Visions, Is.EqualTo(new[] { "A single line." }));
        Assert.That(stories.Whispers, Is.Empty);
        Assert.That(stories.Sightings, Is.Empty);
        Assert.That(stories.Riddles, Is.Empty);
    }

    [Test]
    public void ShufflingKeepsTheAnswerOnTheServerAndLeavesThePoolAlone()
    {
        var stories = Read("""
            {
              "whispers": ["one"],
              "sightings": ["two"],
              "riddles": [{ "question": "Even?", "answers": ["One", "Two", "Three", "Five"], "correct": 1 }]
            }
            """);
        Assert.That(stories.Whispers[0], Is.EqualTo("one"));
        Assert.That(stories.Sightings[0], Is.EqualTo("two"));
        var riddle = stories.Riddles[0];
        var original = new WGPsionicAsked(riddle.Question, new List<string>(riddle.Answers), riddle.Correct, true);
        var random = new RobustRandom();
        random.SetSeed(17);
        var positions = new HashSet<int>();
        for (var i = 0; i < 32; i++)
        {
            var trial = original.Shuffled(random);
            positions.Add(trial.Right);
            Assert.That(trial.Answers[trial.Right], Is.EqualTo("Two"));
            Assert.That(trial.Literal, Is.True);
        }

        Assert.That(positions.Count, Is.GreaterThan(1));
        Assert.That(original.Answers, Is.EqualTo(new[] { "One", "Two", "Three", "Five" }));
        var standard = new WGPsionicAsked("key", new List<string> { "first", "other" }, 0).Shuffled(random);
        Assert.That(standard.Literal, Is.False);
        Assert.That(standard.Answers[standard.Right], Is.EqualTo("first"));
    }

    [TestCase("""{"whispers":["ok"],"visions":["[bold]"]}""")]
    [TestCase("""{"whispers":[null]}""")]
    [TestCase("""{"sightings":["two\nlines"]}""")]
    [TestCase("""{"visions":null}""")]
    [TestCase("""{"riddles":[null]}""")]
    [TestCase("""{"riddles":[{"question":"?", "answers":["a","b","c","A"], "correct":0}]}""")]
    [TestCase("""{"riddles":[{"question":"?", "answers":["a","b","c","d"], "correct":4}]}""")]
    [TestCase("""{"riddles":[{"question":"?", "answers":["a","b"], "correct":1}]}""")]
    public void RejectsInvalidContentAsAWhole(string json)
    {
        Assert.Throws<InvalidDataException>(() => Read(json));
    }

    [TestCase("""{"riddles":[{"question":"?", "answers":["a","b","c","d"]}]}""")]
    [TestCase("""{"whispres":["one"]}""")]
    [TestCase("{")]
    public void RejectsIncompleteOrUnknownFields(string json)
    {
        Assert.Throws<JsonException>(() => Read(json));
    }

    [Test]
    public void RejectsOversizedFilesAndPools()
    {
        Assert.Throws<InvalidDataException>(() => Read(new string(' ', WGFieldStories.MaxBytes + 1)));
        Assert.Throws<InvalidDataException>(() => Read(JsonSerializer.Serialize(new { whispers = new string[129] })));
        Assert.Throws<InvalidDataException>(() => Read(JsonSerializer.Serialize(new { visions = new[] { new string('a', 201) } })));
    }
}
