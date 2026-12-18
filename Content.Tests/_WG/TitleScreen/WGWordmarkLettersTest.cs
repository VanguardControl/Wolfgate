using Content.Client._WG.TitleScreen;
using NUnit.Framework;

namespace Content.Tests._WG.TitleScreen;

/// <summary>The wordmark's letters each have their own slice, with no gap or overlap between them.</summary>
[TestFixture]
[TestOf(typeof(WGWordmarkLetters))]
public sealed class WGWordmarkLettersTest
{
    /// <summary>The slices run end to end across the whole texture.</summary>
    [Test]
    public void SlicesCoverTheWord()
    {
        var at = 0;
        for (var i = 0; i < WGWordmarkLetters.Count; i++)
        {
            var (left, right) = WGWordmarkLetters.Slice(i);
            Assert.That(left, Is.EqualTo(at));
            Assert.That(right, Is.GreaterThan(left));
            at = right;
        }

        Assert.That(at, Is.EqualTo(WGWordmarkLetters.Width));
    }

    /// <summary>A point finds the letter whose slice it is in, and nothing off either end.</summary>
    [Test]
    public void PointsFindTheirLetter()
    {
        for (var i = 0; i < WGWordmarkLetters.Count; i++)
        {
            var (left, right) = WGWordmarkLetters.Slice(i);
            Assert.That(WGWordmarkLetters.At(left), Is.EqualTo(i));
            Assert.That(WGWordmarkLetters.At((left + right) / 2f), Is.EqualTo(i));
            Assert.That(WGWordmarkLetters.At(right - 0.1f), Is.EqualTo(i));
        }

        Assert.That(WGWordmarkLetters.At(-0.1f), Is.Null);
        Assert.That(WGWordmarkLetters.At(WGWordmarkLetters.Width), Is.Null);
    }
}
