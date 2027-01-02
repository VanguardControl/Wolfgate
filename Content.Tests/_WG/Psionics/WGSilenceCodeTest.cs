using Content.Shared._WG.Psionics.Response;
using NUnit.Framework;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Tests._WG.Psionics;

/// <summary>Silence code: a real cipher that keeps a message's shape, and a seal nobody can read back.</summary>
[TestFixture]
[TestOf(typeof(WGSilenceCode))]
public sealed class WGSilenceCodeTest
{
    private const char High = '';
    private const char Low = '';

    [Test]
    public void LettersBecomeShapesAndWordsKeepTheirShape()
    {
        var shapes = WGSilenceCode.Encode("Be still\nnow");
        Assert.That(shapes, Has.Length.EqualTo(12));
        Assert.That(shapes[2], Is.EqualTo(' '));
        Assert.That(shapes[8], Is.EqualTo('\n'));

        // B is the second symbol, high; e the fifth, low. Each word starts high again.
        Assert.That(shapes[0], Is.EqualTo((char) (High + 1)));
        Assert.That(shapes[1], Is.EqualTo((char) (Low + 4)));
        Assert.That(shapes[3], Is.EqualTo((char) (High + 18)));
        Assert.That(shapes[9], Is.EqualTo((char) (High + 13)));

        Assert.That(WGSilenceCode.Encode("be STILL\nNOW"), Is.EqualTo(shapes), "case changed the shapes.");
    }

    [Test]
    public void WhatItCannotSpellBecomesOneMark()
    {
        var shapes = WGSilenceCode.Encode("a[b");
        Assert.That(shapes[1], Is.EqualTo((char) (Low + 43)), "an unknown character should be the mark after the last symbol.");
        Assert.That(shapes, Does.Not.Contain('['), "markup could ride through the cipher.");
    }

    [Test]
    public void ASealCannotBeReadBack()
    {
        const string Words = "the meter is reading 12";
        var plain = WGSilenceCode.Encode(Words);
        var sealedOnce = WGSilenceCode.Encode(Words, 7);
        Assert.That(sealedOnce, Is.Not.EqualTo(plain));
        Assert.That(sealedOnce, Has.Length.EqualTo(plain.Length));
        Assert.That(WGSilenceCode.Encode(Words, 7), Is.EqualTo(sealedOnce), "the same seal should draw the same shapes for everyone.");
        Assert.That(WGSilenceCode.Encode(Words, 8), Is.Not.EqualTo(sealedOnce));

        // Spaces stay where they were, letters stay letters and digits stay digits.
        for (var i = 0; i < plain.Length; i++)
        {
            Assert.That(sealedOnce[i] == ' ', Is.EqualTo(plain[i] == ' '));
            if (plain[i] == ' ')
                continue;

            var index = sealedOnce[i] >= Low ? sealedOnce[i] - Low : sealedOnce[i] - High;
            var was = plain[i] >= Low ? plain[i] - Low : plain[i] - High;
            Assert.That(index < 26, Is.EqualTo(was < 26));
        }
    }

    [Test]
    public void MarkupNamesTheTypeface()
    {
        var markup = WGSilenceCode.Markup(WGSilenceCode.Encode("hi"), Color.White, 22);
        Assert.That(markup, Does.Contain("[font=\"WGSilenceCode\" size=22][color=#FFFFFF]").IgnoreCase);
        Assert.That(markup, Does.EndWith("[/color][/font]"));
        Assert.That(markup, Does.StartWith("[font=\"WGSilenceCode\" size=").And.Contain("]\n[/font][font="),
            "shapes should open with a line break in their own type, or they stand on the line above them.");
        Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(markup));
    }
}
