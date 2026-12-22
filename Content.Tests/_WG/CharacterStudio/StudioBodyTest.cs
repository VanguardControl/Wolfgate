using Content.Client._WG.CharacterStudio;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.CharacterStudio;

/// <summary>What the studio's edits of a body set by default.</summary>
[TestFixture]
[TestOf(typeof(StudioBody))]
public sealed class StudioBodyTest
{
    private const int North = 1;

    /// <summary>A tail draws over clothing from behind until told otherwise, and stops when it is no tail.</summary>
    [Test]
    public void TailDrawsOverClothingFromBehind()
    {
        var body = new BodyRigData();
        StudioBody.Add(body, 0, "Torso");
        var tail = StudioBody.Add(body, 0, "Tail");

        StudioBody.SetKind(body, tail, BodyRigKind.Tail);
        Assert.That(body.Parts[tail].Depth, Is.EqualTo(new[] { BodyRigDepth.Body, BodyRigDepth.Front, BodyRigDepth.Body, BodyRigDepth.Body }));

        StudioBody.SetKind(body, tail, BodyRigKind.None);
        Assert.That(body.Parts[tail].Depth, Has.All.EqualTo(BodyRigDepth.Body));

        body.Parts[tail].Depth[North] = BodyRigDepth.Behind;
        StudioBody.SetKind(body, tail, BodyRigKind.Tail);
        Assert.That(body.Parts[tail].Depth[North], Is.EqualTo(BodyRigDepth.Behind), "A depth set by hand stays.");
    }

    /// <summary>A merged decoration is drawn on its parent, in the frames that move it too, and what hung from it stays.</summary>
    [Test]
    public void MergeDrawsOntoTheParent()
    {
        var body = new BodyRigData();
        var torso = StudioBody.Add(body, 0, "Torso");
        var patch = StudioBody.Add(body, torso, "Patch");
        var ear = StudioBody.Add(body, patch, "Ear");
        Draw(body.Parts[torso], 5, 255, 255, 255);
        Draw(body.Parts[patch], 6, 0, 0, 255);
        body.Parts[torso].Tint = BodyRigTint.Skin;
        body.Parts[patch].Tint = BodyRigTint.None;
        StudioBody.AddFrame(body, BodyRigTrigger.Walk, -1);
        body.Frames(BodyRigTrigger.Walk)![0].Ensure(patch).X[0] = 1;

        Assert.That(StudioBody.CanMerge(body, torso), Is.False, "The torso is no decoration.");
        Assert.That(StudioBody.CanMerge(body, patch), Is.True);
        Assert.That(StudioBody.MergeFixesColours(body, patch), Is.True);
        Assert.That(StudioBody.Merge(body, patch, Color.Red, Color.White), Is.EqualTo(torso));

        Assert.That(body.Parts, Has.Count.EqualTo(2));
        Assert.That(body.Parts[ear - 1].Parent, Is.EqualTo(torso));
        Assert.That(body.Parts[torso].Tint, Is.EqualTo(BodyRigTint.None));
        Assert.That(Pixel(body.Parts[torso].Pixels, 5), Is.EqualTo((255, 0, 0, 255)), "The skin's colour is kept in the art.");
        Assert.That(Pixel(body.Parts[torso].Pixels, 6), Is.EqualTo((0, 0, 255, 255)));

        var moved = body.Frames(BodyRigTrigger.Walk)![0].Get(torso)?.Pixels;
        Assert.That(moved, Is.Not.Null);
        Assert.That(Pixel(moved!, 5), Is.EqualTo((255, 0, 0, 255)));
        Assert.That(Pixel(moved!, 6), Is.EqualTo((0, 0, 0, 0)));
        Assert.That(Pixel(moved!, 7), Is.EqualTo((0, 0, 255, 255)));
    }

    /// <summary>Draws one pixel of a part's front, at a column of the tenth row.</summary>
    private static void Draw(BodyRigPart part, int x, byte r, byte g, byte b)
    {
        var at = BodyRigRules.PixelIndex(BodyRigRules.FrameSize, 0, x, 10);
        (part.Pixels[at], part.Pixels[at + 1], part.Pixels[at + 2], part.Pixels[at + 3]) = (r, g, b, 255);
    }

    private static (int, int, int, int) Pixel(byte[] sheet, int x)
    {
        var at = BodyRigRules.PixelIndex(BodyRigRules.FrameSize, 0, x, 10);
        return (sheet[at], sheet[at + 1], sheet[at + 2], sheet[at + 3]);
    }
}
