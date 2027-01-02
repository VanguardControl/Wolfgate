using System;
using System.Linq;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;

namespace Content.Tests._WG.BodyRig;

/// <summary>The strikes of a body: which goes with a blow, what a body may have of them, and how they are stored.</summary>
[TestFixture]
[TestOf(typeof(BodyRigAnimation))]
public sealed class BodyRigStrikeTest
{
    private const int Leg = 1;
    private const int Rear = 0;
    private const int Shake = 1;
    private const string Invalid = "wg-body-rig-error-invalid";

    private static BodyRigData Body(params BodyRigAnimation[] strikes)
    {
        var rig = new BodyRigData();
        rig.Parts.Add(new BodyRigPart { Kind = BodyRigKind.Torso, Side = BodyRigSide.Middle, Pixels = Sheet(10, 6, 12, 10) });
        rig.Parts.Add(new BodyRigPart { Kind = BodyRigKind.Leg, Side = BodyRigSide.Right, Parent = 0, Pixels = Sheet(12, 16, 4, 8) });
        rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Rear Up", Play = BodyRigPlay.Hold, Stays = true, Frames = { Frame(1), Frame(2) } });
        rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Shake", Play = BodyRigPlay.Once, Frames = { Frame(1) } });
        rig.Animations.Add(new BodyRigAnimation { Frames = { Frame(1), Frame(-1) } });
        rig.Animations.AddRange(strikes);
        return rig;
    }

    private static BodyRigAnimation Strike(BodyRigBlow blow, BodyRigAttack attack = BodyRigAttack.Any, int pose = -1, int frames = 2, int time = 60)
    {
        return new BodyRigAnimation { Trigger = BodyRigTrigger.Strike, Blow = blow, Attack = attack, Pose = pose, Frames = Enumerable.Range(1, frames).Select(x => Frame(x, time)).ToList() };
    }

    private static BodyRigFrame Frame(int x, int time = 100)
    {
        return new BodyRigFrame { Time = time, Parts = { new BodyRigFramePart { Part = Leg, X = new[] { x, x, x, x } } } };
    }

    private static byte[] Sheet(int left, int top, int width, int height)
    {
        var sheet = new byte[BodyRigRules.SheetBytes(BodyRigRules.FrameSize)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var y = top; y < top + height; y++)
            {
                sheet.AsSpan(BodyRigRules.PixelIndex(BodyRigRules.FrameSize, f, left, y), width * 4).Fill(255);
            }
        }

        return sheet;
    }

    private static string Check(BodyRigData rig)
    {
        return BodyRigRules.Validate(rig, BodyRigRules.Limits.Default);
    }

    /// <summary>A strike of the attack goes before the one for all attacks, one light blow does for both ways, and none is borrowed from another pose.</summary>
    [Test]
    public void FindsTheStrikeForABlow()
    {
        var rig = Body(
            Strike(BodyRigBlow.Swing), Strike(BodyRigBlow.Windup), Strike(BodyRigBlow.Windup, BodyRigAttack.Sunder), Strike(BodyRigBlow.Release, BodyRigAttack.Stab),
            Strike(BodyRigBlow.Swing, pose: Rear), Strike(BodyRigBlow.SwingBack, pose: Rear));
        Assert.That(Check(rig), Is.Null, "It is a good body.");

        Assert.That(Of(-1, BodyRigBlow.Swing, BodyRigAttack.Slash), Is.EqualTo((-1, BodyRigBlow.Swing, BodyRigAttack.Any)));
        Assert.That(Of(-1, BodyRigBlow.SwingBack, BodyRigAttack.Slash), Is.EqualTo((-1, BodyRigBlow.Swing, BodyRigAttack.Any)), "There is only one way.");
        Assert.That(Of(-1, BodyRigBlow.Windup, BodyRigAttack.Sunder), Is.EqualTo((-1, BodyRigBlow.Windup, BodyRigAttack.Sunder)), "It has its own.");
        Assert.That(Of(-1, BodyRigBlow.Windup, BodyRigAttack.Blunt), Is.EqualTo((-1, BodyRigBlow.Windup, BodyRigAttack.Any)));
        Assert.That(Of(-1, BodyRigBlow.Release, BodyRigAttack.Slash), Is.Null, "Only a stab is let go.");
        Assert.That(Of(Rear, BodyRigBlow.SwingBack, BodyRigAttack.Any), Is.EqualTo((Rear, BodyRigBlow.SwingBack, BodyRigAttack.Any)));
        Assert.That(Of(Rear, BodyRigBlow.Windup, BodyRigAttack.Any), Is.Null, "That is the standing body's.");

        (int, BodyRigBlow, BodyRigAttack)? Of(int pose, BodyRigBlow blow, BodyRigAttack attack)
        {
            if (rig.StrikeFor(pose, blow, attack) is not { } number)
                return null;

            Assert.That(BodyRigData.PoseOfStrike(number), Is.EqualTo(pose), "Its number says the pose.");
            var strike = rig.Animation(BodyRigTrigger.Strike, number)!;
            return (strike.Pose, strike.Blow, strike.Attack);
        }
    }

    /// <summary>No two strikes have the same number, whatever they are for.</summary>
    [Test]
    public void EveryStrikeHasItsNumber()
    {
        var numbers = Enumerable.Range(-1, BodyRigRules.MaxPosesCap + 1)
            .SelectMany(pose => Enum.GetValues<BodyRigBlow>().SelectMany(blow => Enum.GetValues<BodyRigAttack>().Select(attack => BodyRigData.StrikeOf(pose, blow, attack))))
            .ToList();
        Assert.That(numbers, Is.Unique);
    }

    /// <summary>A strike ends by itself, takes no longer than the slowest weapons need, and is for a pose that is held.</summary>
    [Test]
    public void ChecksStrikes()
    {
        var rig = Body(Strike(BodyRigBlow.Release, pose: Rear), Strike(BodyRigBlow.Swing));
        rig.Animations[^1].Play = BodyRigPlay.Loop;
        rig.Animations[^1].Name = "Slam";
        rig.Animations[^1].Stays = true;
        rig.Animation(BodyRigTrigger.Walk)!.Blow = BodyRigBlow.Release;
        Assert.That(Check(rig), Is.Null, "What doesn't apply is put right.");
        Assert.That(rig.Animation(BodyRigTrigger.Walk)!.Blow, Is.EqualTo(BodyRigBlow.Swing), "A walk is no blow.");
        var strikes = rig.Animations.FindAll(animation => animation.Trigger == BodyRigTrigger.Strike);
        Assert.That(strikes.ConvertAll(strike => (strike.Pose, strike.Play, strike.Name, strike.Stays)), Is.EqualTo(new[] { (-1, BodyRigPlay.Once, "", false), (Rear, BodyRigPlay.Once, "", false) }));

        Bad("wg-body-rig-error-strike-pose", Strike(BodyRigBlow.Swing, pose: Shake), "That one ends.");
        Bad("wg-body-rig-error-strike-pose", Strike(BodyRigBlow.Swing, pose: 2), "There are two poses.");
        Bad("wg-body-rig-error-strike-time", Strike(BodyRigBlow.Windup, frames: 3, time: 501), "Too long.");
        Bad(null, Strike(BodyRigBlow.Windup, frames: 3, time: 500), "Just right.");
        Bad(Invalid, Strike((BodyRigBlow) 4), "No such blow.");
        Bad(Invalid, Strike(BodyRigBlow.Swing, (BodyRigAttack) 5), "No such attack.");
        Bad("wg-body-rig-error-frames", Strike(BodyRigBlow.Swing, frames: BodyRigRules.MaxFramesCap + 1), "As for any animation.");
        Assert.That(Check(Body(Strike(BodyRigBlow.Swing), Strike(BodyRigBlow.Swing))), Is.EqualTo(Invalid), "One of each.");

        var many = Enum.GetValues<BodyRigAttack>().SelectMany(attack => Enum.GetValues<BodyRigBlow>().Select(blow => Strike(blow, attack, frames: 4))).ToArray();
        Assert.That(Check(Body(many)), Is.EqualTo("wg-body-rig-error-total-frames"), "They count with the walks and poses.");

        static void Bad(string error, BodyRigAnimation strike, string why)
        {
            Assert.That(Check(Body(strike)), Is.EqualTo(error), why);
        }
    }

    /// <summary>Strikes go with the pose they are for.</summary>
    [Test]
    public void StrikesGoWithTheirPose()
    {
        var rig = Body(Strike(BodyRigBlow.Swing), Strike(BodyRigBlow.Swing, pose: Rear));
        rig.Animations.Insert(0, new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Sit", Play = BodyRigPlay.Hold, Frames = { Frame(3) } });
        rig.Animations.Add(Strike(BodyRigBlow.Release, pose: Rear + 1));
        Assert.That(Check(rig), Is.Null, "It is a good body.");
        rig.RemoveAnimations(animation => animation.Name == "Sit");
        Assert.That(Check(rig), Is.Null, "It is one still.");
        Assert.That(rig.Animations.FindAll(animation => animation.Trigger == BodyRigTrigger.Strike).ConvertAll(strike => (strike.Pose, strike.Blow)),
            Is.EqualTo(new[] { (-1, BodyRigBlow.Swing), (Rear, BodyRigBlow.Release) }), "One left with its pose, and one has it by another number.");
    }

    /// <summary>A rearing blow makes nobody larger to hit, heavier or hungrier.</summary>
    [Test]
    public void StrikesDontChangeTheSize()
    {
        var tall = Strike(BodyRigBlow.Windup);
        tall.Frames[0].Parts[0].Pixels = Sheet(2, 0, 28, 30);
        var (plain, strikes) = (BodyRigSize.Dimensions(Body()), BodyRigSize.Dimensions(Body(tall)));
        Assert.That((strikes.Pixels, strikes.Solid, strikes.Width, strikes.Height), Is.EqualTo((plain.Pixels, plain.Solid, plain.Width, plain.Height)));
    }

    /// <summary>
    /// Strikes are stored in a version of their own, which what can't read it refuses as a whole, and only for bodies with any: all others
    /// keep their bytes, and so their hashes.
    /// </summary>
    [Test]
    [TestCase(BodyRigForm.Raw)]
    [TestCase(BodyRigForm.Png)]
    [TestCase(BodyRigForm.Packed)]
    public void StoresStrikes(BodyRigForm form)
    {
        var rig = Body(Strike(BodyRigBlow.SwingBack, BodyRigAttack.Blunt), Strike(BodyRigBlow.Release, BodyRigAttack.Sunder, Rear));
        Assert.That(Check(rig), Is.Null, "It is a good body.");
        var bytes = BodyRigCodec.Encode(rig, form);
        Assert.That(bytes[4], Is.EqualTo(15), "It needs the version that holds it.");
        var read = Read(bytes);
        Assert.That(read, Is.Not.Null, "It is read.");
        Assert.That(read!.Animations.ConvertAll(Of), Is.EqualTo(rig.Animations.ConvertAll(Of)), "Nothing is lost.");
        Assert.That(BodyRigCodec.Encode(read, false), Is.EqualTo(BodyRigCodec.Encode(rig, false)), "Its hash stays.");
        Assert.That(BodyRigCodec.Encode(rig.Clone(), false), Is.EqualTo(BodyRigCodec.Encode(rig, false)), "A copy is the same.");

        rig.RemoveAnimations(animation => animation.Trigger == BodyRigTrigger.Strike);
        var plain = Body();
        Check(plain);
        Assert.That(BodyRigCodec.Encode(rig, form)[4], Is.EqualTo(6), "Without any it is as before.");
        Assert.That(BodyRigCodec.Encode(rig, false), Is.EqualTo(BodyRigCodec.Encode(plain, false)), "In every byte.");

        bytes[4] = 16;
        Assert.That(Read(bytes), Is.Null, "What is newer still is refused.");
        for (byte old = 5; old < 15; old++)
        {
            bytes[4] = old;
            Assert.That(Read(bytes), Is.Null, $"No body of version {old} has strikes.");
        }

        BodyRigData Read(byte[] data)
        {
            return form == BodyRigForm.Packed ? BodyRigCodec.Unpack(data, BodyRigCaps.Ordinary, out _) : BodyRigCodec.Decode(data, BodyRigTestPixels.Read);
        }

        static (BodyRigTrigger, int, BodyRigBlow, BodyRigAttack, int) Of(BodyRigAnimation animation)
        {
            return (animation.Trigger, animation.Pose, animation.Blow, animation.Attack, animation.Frames.Count);
        }
    }
}
