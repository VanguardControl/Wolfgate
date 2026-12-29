using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.CharacterStudio;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.BodyRig;

/// <summary>Items put in boxes and under parts, the kinds of a slot, and garments worn from another side.</summary>
[TestFixture]
[TestOf(typeof(BodyRigFit))]
public sealed class BodyRigItemFitTest
{
    private const int Torso = 0;
    private const int Tail = 1;
    private const int Tip = 2;

    /// <summary>A torso with a tail over its right half and a tip over the end of that.</summary>
    private static BodyRigData Body(int canvas = BodyRigRules.MaxCanvas)
    {
        var rig = new BodyRigData { Canvas = canvas, FrameX = canvas == 64 ? 16 : 0, FrameY = canvas == 64 ? 32 : 0 };
        rig.Parts.Add(Part(rig, BodyRigKind.Torso, -1, 8, 8, 16, 16, 0));
        rig.Parts.Add(Part(rig, BodyRigKind.Tail, Torso, 16, 8, 10, 4, 1));
        rig.Parts.Add(Part(rig, BodyRigKind.None, Tail, 24, 8, 2, 4, 2));
        return rig;
    }

    /// <summary>A block at a place of the human frame.</summary>
    private static BodyRigPart Part(BodyRigData rig, BodyRigKind kind, int parent, int left, int top, int width, int height, int order)
    {
        var part = new BodyRigPart { Kind = kind, Parent = parent, Pixels = Sheet(rig, left, top, width, height) };
        Array.Fill(part.Order, order);
        return part;
    }

    private static byte[] Sheet(BodyRigData rig, int left, int top, int width, int height)
    {
        var sheet = new byte[BodyRigRules.SheetBytes(rig.Canvas)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < width * height; i++)
            {
                sheet.AsSpan(BodyRigRules.PixelIndex(rig.Canvas, f, rig.FrameX + left + i % width, rig.FrameY + top + i / width), 4).Fill(255);
            }
        }

        return sheet;
    }

    /// <summary>An item that fills a block of the 32x32 frame.</summary>
    private static BodyRigItemArt Item(int left, int top, int width, int height)
    {
        var points = new List<Vector2>();
        for (var i = 0; i < width * height; i++)
        {
            points.Add(new Vector2(left + i % width - 15.5f, top + i / width - 15.5f));
        }

        return new BodyRigItemArt(new Vector2(left - 16, top - 16), new Vector2(left + width - 16, top + height - 16), points);
    }

    private static BodyRigAnchor Anchor(BodyRigAnchorSlot slot, BodyRigBox box = default, BodyRigOrder order = BodyRigOrder.None, int beside = -1)
    {
        var anchor = new BodyRigAnchor { Slot = slot };
        Array.Fill(anchor.Boxes, box);
        Array.Fill(anchor.Orders, order);
        Array.Fill(anchor.Beside, beside);
        return anchor;
    }

    /// <summary>Where on the canvas an item's visible pixels end up.</summary>
    private static (float Left, float Top, float Right, float Bottom) Shown(BodyRigData rig, BodyRigAnchorSlot slot, BodyRigItemArt art, params BodyRigAnchor[] anchors)
    {
        var place = BodyRigFit.Settle(rig, slot, BodyRigPlace.Of(rig, slot, 0, new List<BodyRigAnchor>(anchors)), art);
        var corners = new[] { art.Min, art.Max }.Select(corner => place.Put(corner) + (Vector2) place.Move + BodyRigFit.Middle(rig)).ToArray();
        return (Math.Min(corners[0].X, corners[1].X), Math.Min(corners[0].Y, corners[1].Y), Math.Max(corners[0].X, corners[1].X), Math.Max(corners[0].Y, corners[1].Y));
    }

    [Test]
    public void WithoutABoxNothingChanges()
    {
        var rig = Body();
        var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Head, X = new[] { 3, 0, 0, 0 }, Turn = new[] { 30, 0, 0, 0 }, Scale = 150 };
        var place = BodyRigPlace.Of(rig, BodyRigAnchorSlot.Head, 0, new List<BodyRigAnchor> { anchor, null });
        Assert.That(BodyRigFit.Settle(rig, BodyRigAnchorSlot.Head, place, Item(4, 4, 6, 6)), Is.EqualTo(place), "It is placed as before.");
        Assert.That(place.Size, Is.EqualTo(new Vector2(1.5f, 1.5f)), "It is as large as before.");
        Assert.That(place.Order, Is.EqualTo(BodyRigOrder.None), "It is over the body.");
        Assert.That(anchor.IsFitted, Is.False, "It needs no new version.");
        rig.Anchors.Add(anchor);
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        Assert.That(BodyRigCodec.Encode(rig, false)[4], Is.EqualTo(11), "It is stored as before.");
    }

    [Test]
    public void SmallAndLargeItemsShareABox()
    {
        var rig = Body();
        var small = Item(2, 3, 4, 4);
        var large = Item(6, 1, 20, 28);
        var box = new BodyRigBox(20, 30, 12, 12, BodyRigHold.Bottom);
        foreach (var art in new[] { small, large })
        {
            var (left, _, right, bottom) = Shown(rig, BodyRigAnchorSlot.Back, art, Anchor(BodyRigAnchorSlot.Back, box));
            Assert.That(bottom, Is.EqualTo(42), "It sits on the bottom of the box.");
            Assert.That((left + right) / 2, Is.EqualTo(26).Within(0.5f), "It is in the middle of it.");
            Assert.That(right - left, Is.EqualTo(art.Max.X - art.Min.X), "It keeps its size.");
        }

        // Moved from there by what the anchors say besides.
        var moved = Anchor(BodyRigAnchorSlot.Back, box);
        moved.Y[0] = -3;
        Assert.That(Shown(rig, BodyRigAnchorSlot.Back, small, moved, new BodyRigAnchor { X = new[] { 5, 0, 0, 0 } }), Is.EqualTo((29f, 35f, 33f, 39f)), "Moves come on top.");
        Assert.That(Shown(rig, BodyRigAnchorSlot.Back, small, Anchor(BodyRigAnchorSlot.Back, box with { Hold = BodyRigHold.TopRight })).Item2, Is.EqualTo(30), "Held to the top.");

        // A frame's box takes the place of the body's.
        var frame = Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(0, 0, 4, 4));
        Assert.That(Shown(rig, BodyRigAnchorSlot.Back, small, Anchor(BodyRigAnchorSlot.Back, box), frame), Is.EqualTo((0f, 0f, 4f, 4f)), "The last box counts.");
    }

    /// <summary>A frame can take an item out of the box the standing body has it in, and a later one put it in another.</summary>
    [Test]
    public void FramesTakeBoxesAway()
    {
        var rig = Body();
        var item = Item(2, 3, 4, 4);
        var box = new BodyRigBox(20, 30, 12, 12, BodyRigHold.TopLeft, BodyRigStretch.Fill);
        var standing = Anchor(BodyRigAnchorSlot.Hand, box);
        standing.X[0] = 2;
        var says = Anchor(BodyRigAnchorSlot.Hand, BodyRigBox.NoBox);
        says.Y[0] = 5;
        Assert.Multiple(() =>
        {
            Assert.That(Shown(rig, BodyRigAnchorSlot.Hand, item, standing, new BodyRigAnchor()), Is.EqualTo((22f, 30f, 30f, 38f)), "Saying nothing keeps it.");
            Assert.That(Shown(rig, BodyRigAnchorSlot.Hand, item, standing, says), Is.EqualTo((20f, 40f, 24f, 44f)), "It is where it is without a box, in its own size.");
            Assert.That(Shown(rig, BodyRigAnchorSlot.Hand, item, standing, says, Anchor(BodyRigAnchorSlot.Hand, box)).Left, Is.EqualTo(22), "The last one decides.");
            Assert.That(BodyRigBox.NoBox.IsSet, Is.False, "It isn't a box.");
            Assert.That(BodyRigBox.NoBox.Moved(3, 3, 32).IsNoBox, Is.True, "It is the same on any canvas.");
            Assert.That(BodyRigBox.NoBox.Mirrored(64).IsNoBox, Is.True, "And in a mirror.");
        });

        // It is stored in a frame, and means nothing on a standing body.
        rig.Anchors.Add(Anchor(BodyRigAnchorSlot.Back, BodyRigBox.NoBox));
        rig.Animations.Add(new BodyRigAnimation { Frames = { new BodyRigFrame { Anchors = { Anchor(BodyRigAnchorSlot.Back, BodyRigBox.NoBox) } } } });
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        Assert.That(rig.Anchors[0].Boxes, Is.All.EqualTo(default(BodyRigBox)), "There is nothing to undo.");
        Assert.That(rig.Animations[0].Frames[0].Anchors, Has.Count.EqualTo(1), "It does something.");
        var bytes = BodyRigCodec.Encode(rig, false);
        Assert.That(bytes[4], Is.EqualTo(13), "The version that holds it.");
        var read = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read)!;
        Assert.That(read.Animations[0].Frames[0].Anchors[0].Boxes, Is.All.EqualTo(BodyRigBox.NoBox), "It is read again.");
        Assert.That(BodyRigCodec.Encode(read, false), Is.EqualTo(bytes), "Nothing is lost.");
        rig.Animations.Clear();
        Assert.That(BodyRigCodec.Encode(rig, false)[4], Is.LessThan(13), "Without the frame it is stored as before.");
    }

    /// <summary>Each hand tells long weapons and those held in both hands from the rest.</summary>
    [Test]
    public void HandsHaveKinds()
    {
        Assert.That(BodyRigFit.KindsOf(BodyRigAnchorSlot.Hand), Is.EqualTo(new[] { BodyRigItemKind.LongWeapon, BodyRigItemKind.WieldedWeapon }), "The kinds.");
        Assert.That(BodyRigFit.KindsOf(BodyRigAnchorSlot.Back), Does.Not.Contain(BodyRigItemKind.WieldedWeapon), "Nothing on the back is held.");
        var rig = Body();
        rig.Parts[Tip].Kind = BodyRigKind.Hand;
        rig.Parts[Tip].Side = BodyRigSide.Right;
        foreach (var kind in new[] { BodyRigItemKind.Any, BodyRigItemKind.LongWeapon, BodyRigItemKind.WieldedWeapon })
        {
            rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand, Part = Tip, Kind = kind, Turn = new[] { 30 * (int) kind, 0, 0, 0 } });
        }

        var frame = new BodyRigFrame();
        frame.EnsureAnchor(BodyRigAnchorSlot.Hand, Tip, BodyRigItemKind.WieldedWeapon).Turn[0] = 5;
        rig.Animations.Add(new BodyRigAnimation { Frames = { frame } });
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        var read = BodyRigCodec.Decode(BodyRigCodec.Encode(rig, false), BodyRigTestPixels.Read)!;
        Assert.That(read.AnchorFor(BodyRigAnchorSlot.Hand, Tip, BodyRigItemKind.WieldedWeapon)!.Turn[0], Is.EqualTo(30 * (int) BodyRigItemKind.WieldedWeapon), "It is read again.");
        Assert.That(read.AnchorFor(BodyRigAnchorSlot.Hand, Tip, BodyRigItemKind.LongWeapon)!.Turn[0], Is.EqualTo(30 * (int) BodyRigItemKind.LongWeapon), "Another place for one hand.");
        Assert.That(read.Animations[0].Frames[0].AnchorFor(BodyRigAnchorSlot.Hand, Tip, BodyRigItemKind.LongWeapon), Is.Null, "The frame is for the one kind.");
        Assert.That(StudioBody.Anchor(read, BodyRigAnchorSlot.Hand, Tip, BodyRigItemKind.LongWeapon).Part, Is.EqualTo(Tip), "It is on its hand.");
        rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Kind = BodyRigItemKind.WieldedWeapon });
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.EqualTo("wg-body-rig-error-invalid"), "Only hands have it.");
    }

    [Test]
    public void ItemsAreStretchedWithinLimits()
    {
        var rig = Body();
        var item = Item(10, 10, 10, 5);
        (float Width, float Height) Size(BodyRigAnchorSlot slot, BodyRigStretch stretch, int width, int height, int turn = 0)
        {
            var anchor = Anchor(slot, new BodyRigBox(10, 10, width, height, BodyRigHold.Middle, stretch));
            anchor.Turn[0] = turn;
            var (left, top, right, bottom) = Shown(rig, slot, item, anchor);
            return (right - left, bottom - top);
        }

        Assert.Multiple(() =>
        {
            Assert.That(Size(BodyRigAnchorSlot.Head, BodyRigStretch.Fit, 15, 30), Is.EqualTo((15f, 7.5f)), "As large as fits.");
            Assert.That(Size(BodyRigAnchorSlot.Head, BodyRigStretch.Fit, 40, 40), Is.EqualTo((20f, 10f)), "Twice its size at most.");
            Assert.That(Size(BodyRigAnchorSlot.Head, BodyRigStretch.Fit, 2, 2), Is.EqualTo((5f, 2.5f)), "Half its size at least.");
            Assert.That(Size(BodyRigAnchorSlot.Head, BodyRigStretch.Fill, 12, 6), Is.EqualTo((12f, 6f)).Within(0.01f), "It fills the box.");
            Assert.That(Size(BodyRigAnchorSlot.Head, BodyRigStretch.Fill, 10, 10), Is.EqualTo((10f, 7.5f)), "Half as much again one way than the other at most.");
            Assert.That(Size(BodyRigAnchorSlot.Head, BodyRigStretch.Fill, 6, 12, 90), Is.EqualTo((6f, 12f)).Within(0.01f), "Turned, it fills it too.");
            Assert.That(Size(BodyRigAnchorSlot.Head, BodyRigStretch.None, 2, 2), Is.EqualTo((10f, 5f)), "It keeps its size.");
        });

        // What can be a weapon is never drawn smaller than it is.
        foreach (var slot in new[] { BodyRigAnchorSlot.Back, BodyRigAnchorSlot.Belt, BodyRigAnchorSlot.SuitStorage, BodyRigAnchorSlot.Hand })
        {
            foreach (var stretch in new[] { BodyRigStretch.Fit, BodyRigStretch.Fill })
            {
                Assert.That(Size(slot, stretch, 1, 1), Is.EqualTo((10f, 5f)), $"{slot} {stretch}");
                Assert.That(Size(slot, stretch, 1, 10).Height, Is.GreaterThanOrEqualTo(5), $"{slot} {stretch}");
            }
        }
    }

    [Test]
    public void WhatMustBeSeenIsSeen()
    {
        var rig = Body();
        var anchor = Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(60, 60, 4, 4));
        Array.Fill(anchor.X, 64);
        Array.Fill(anchor.Hides, true);
        var (left, top, right, bottom) = Shown(rig, BodyRigAnchorSlot.Back, Item(0, 0, 8, 8), anchor);
        Assert.That((left + right) / 2, Is.LessThanOrEqualTo(64), "Its middle stays on the canvas.");
        Assert.That((top + bottom) / 2, Is.LessThanOrEqualTo(64), "Its middle stays on the canvas.");
        Assert.That(BodyRigPlace.Of(rig, BodyRigAnchorSlot.Back, 0, new List<BodyRigAnchor> { anchor }).Hidden, Is.False, "It can't be hidden from all sides.");
    }

    /// <summary>The tail goes over a strap, and the strap over the torso.</summary>
    [Test]
    public void PartsCoverItems()
    {
        var rig = Body();
        var showing = new[] { true, true, true };
        var middle = BodyRigFit.Middle(rig);
        bool At(bool[] cover, int x, int y) => cover[(rig.FrameY + y) * rig.Canvas + rig.FrameX + x];

        var over = BodyRigFit.Cover(rig, showing, 0, BodyRigOrder.Over, Torso);
        Assert.Multiple(() =>
        {
            Assert.That(At(over, 18, 9), Is.True, "The tail is over it.");
            Assert.That(At(over, 25, 9), Is.True, "So is what is over the tail.");
            Assert.That(At(over, 10, 9), Is.False, "The torso isn't.");
        });
        var under = BodyRigFit.Cover(rig, showing, 0, BodyRigOrder.Under, Torso);
        Assert.That(At(under, 10, 20), Is.True, "Under the torso it is covered by that too.");
        var tail = BodyRigFit.Cover(rig, showing, 0, BodyRigOrder.Over, Tail);
        Assert.That(At(tail, 18, 9), Is.False, "It is over the tail.");
        Assert.That(At(tail, 25, 9), Is.True, "Not over its tip.");
        Assert.That(BodyRigFit.Cover(rig, showing, 0, BodyRigOrder.Top, Torso), Is.Null, "Nothing covers it.");
        Assert.That(At(BodyRigFit.Cover(rig, new[] { true, true, false }, 0, BodyRigOrder.Over, Tail), 25, 9), Is.False, "A lost part covers nothing.");

        // In a frame, where the frame has the parts.
        var frame = new BodyRigFrame();
        frame.Ensure(Tail).Y = new[] { 10, 10, 10, 10 };
        frame.Ensure(Tip).Pixels = Sheet(rig, 0, 0, 2, 2);
        var posed = BodyRigFit.Cover(rig, showing, 0, BodyRigOrder.Over, Torso, frame, BodyRigPose.Moves(rig, frame));
        Assert.Multiple(() =>
        {
            Assert.That(At(posed, 18, 9), Is.False, "The tail went down.");
            Assert.That(At(posed, 18, 19), Is.True, "It is there now.");
            Assert.That(At(posed, 1, 1), Is.True, "The tip is where it was drawn anew.");
            Assert.That(At(posed, 25, 9), Is.False, "And not where it stood.");
        });

        // The same in a step of a loop, which goes along with the frame.
        var step = new BodyRigFrame();
        step.Ensure(Tail).X = new[] { -4, -4, -4, -4 };
        var loops = new List<(BodyRigFrame, Vector2i[][])> { (step, BodyRigPose.Moves(rig, step)) };
        var wagged = BodyRigFit.Cover(rig, showing, 0, BodyRigOrder.Over, Torso, loops: loops);
        Assert.That(At(wagged, 13, 9), Is.True, "The tail wagged.");
        Assert.That(At(wagged, 25, 9), Is.False, "It is gone from where it was.");

        // A point of an item is covered where its place has it.
        var place = new BodyRigPlace { Turn = 90, Move = new Vector2i(2, -6) };
        var point = new Vector2(-0.5f, -0.5f);
        var there = (middle + place.Put(point) + (Vector2) place.Move).Floored();
        Assert.That(BodyRigFit.IsCovered(rig, over, place, Vector2i.Zero, point), Is.EqualTo(over[there.Y * rig.Canvas + there.X]), "Turned and moved.");
    }

    /// <summary>What can be a weapon only goes under parts while enough of it shows.</summary>
    [Test]
    public void WeaponsAreNotHiddenByParts()
    {
        var rig = Body();
        var cover = BodyRigFit.Cover(rig, new[] { true, true, true }, 0, BodyRigOrder.Under, Torso);
        var hidden = Item(10, 14, 6, 6);
        // A quarter of it is off the torso, and then half.
        var peeking = Item(5, 14, 12, 6);
        var showing = Item(2, 14, 12, 6);
        foreach (var slot in new[] { BodyRigAnchorSlot.Hand, BodyRigAnchorSlot.Back, BodyRigAnchorSlot.SuitStorage, BodyRigAnchorSlot.Belt, BodyRigAnchorSlot.Mount })
        {
            Assert.That(BodyRigFit.MayGoUnder(rig, slot, cover, default, Vector2i.Zero, hidden), Is.False, $"{slot}: nothing of it would show.");
            Assert.That(BodyRigFit.MayGoUnder(rig, slot, cover, default, Vector2i.Zero, peeking), Is.False, $"{slot}: hardly anything would.");
            Assert.That(BodyRigFit.MayGoUnder(rig, slot, cover, default, Vector2i.Zero, showing), Is.True, $"{slot}: enough of it does.");
            Assert.That(BodyRigFit.MayGoUnder(rig, slot, cover, default, Vector2i.Zero, null), Is.False, $"{slot}: nobody knows.");
        }

        Assert.That(BodyRigFit.MayGoUnder(rig, BodyRigAnchorSlot.Neck, cover, default, Vector2i.Zero, hidden), Is.True, "A scarf may be hidden.");
    }

    [Test]
    public void StoresFittedItems([Values] BodyRigForm form)
    {
        var rig = Body();
        var satchel = Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(1, 2, 63, 62, BodyRigHold.BottomRight, BodyRigStretch.Fill), BodyRigOrder.Under, Tip);
        satchel.Kind = BodyRigItemKind.Satchel;
        satchel.View[2] = 1;
        rig.Anchors.Add(satchel);
        rig.Anchors.Add(Anchor(BodyRigAnchorSlot.Back, default, BodyRigOrder.Over, Torso));
        rig.Parts[Torso].ClothFrom[2] = 1;
        rig.Parts[Torso].ClothTurn[3] = 3;
        var frame = new BodyRigFrame();
        frame.Anchors.Add(Anchor(BodyRigAnchorSlot.Back, default, BodyRigOrder.Top));
        rig.Animations.Add(new BodyRigAnimation { Frames = { frame } });
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        Assert.That(rig.Anchors[0].Kind, Is.EqualTo(BodyRigItemKind.Any), "The anchor for all goes first.");

        var bytes = BodyRigCodec.Encode(rig, form);
        Assert.That(bytes[4], Is.EqualTo(13), "The version that holds it.");
        var read = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read)!;
        Assert.That(read, Is.Not.Null, "It is read again.");
        Assert.That(BodyRigCodec.Encode(read, false), Is.EqualTo(BodyRigCodec.Encode(rig, false)), "Nothing is lost.");
        var back = read.AnchorFor(BodyRigAnchorSlot.Back, -1, BodyRigItemKind.Satchel)!;
        Assert.Multiple(() =>
        {
            Assert.That(back.Boxes[3], Is.EqualTo(new BodyRigBox(1, 2, 63, 62, BodyRigHold.BottomRight, BodyRigStretch.Fill)), "Its box.");
            Assert.That((back.Orders[0], back.Beside[0], back.View[2]), Is.EqualTo((BodyRigOrder.Under, Tip, 1)), "Its order and side.");
            Assert.That(read.AnchorFor(BodyRigAnchorSlot.Back, -1, BodyRigItemKind.Tank)!.Orders[0], Is.EqualTo(BodyRigOrder.Over), "Others go by the one for all.");
            Assert.That(read.Animations[0].Frames[0].AnchorFor(BodyRigAnchorSlot.Back, -1, BodyRigItemKind.Satchel)!.Orders[0], Is.EqualTo(BodyRigOrder.Top), "In a frame too.");
            Assert.That((read.Parts[Torso].ClothFrom[2], read.Parts[Torso].ClothTurn[3]), Is.EqualTo((1, 3)), "Its cloth.");
            Assert.That(read.Clone().Parts[Torso].ClothFrom[2], Is.EqualTo(1), "A copy has it.");
        });
        for (var length = 11; length < bytes.Length; length += 101)
        {
            Assert.That(BodyRigCodec.Decode(bytes.AsSpan(0, length).ToArray(), BodyRigTestPixels.Read), Is.Null, $"Cut at {length}.");
        }
    }

    [Test]
    public void RejectsBadFits()
    {
        void Bad(string why, BodyRigAnchor anchor, bool frame = false)
        {
            var rig = Body();
            if (frame)
                rig.Animations.Add(new BodyRigAnimation { Frames = { new BodyRigFrame { Anchors = { anchor } } } });
            else
                rig.Anchors.Add(anchor);

            Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.EqualTo("wg-body-rig-error-invalid"), why);
        }

        Bad("No such part.", Anchor(BodyRigAnchorSlot.Back, default, BodyRigOrder.Over, 3));
        Bad("No part.", Anchor(BodyRigAnchorSlot.Back, default, BodyRigOrder.Under), true);
        Bad("No such order.", Anchor(BodyRigAnchorSlot.Back, default, (BodyRigOrder) 9, 0));
        Bad("Off the canvas.", Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(60, 0, 5, 5)));
        Bad("Off the canvas.", Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(-1, 0, 5, 5)), true);
        Bad("Without a height.", Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(0, 0, 5, 0)));
        Bad("No such hold.", Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(0, 0, 5, 5, (BodyRigHold) 12)));
        Bad("Too wide to count.", Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(1, 0, int.MaxValue, 5)));
        Bad("No cloaks on the back.", new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Kind = BodyRigItemKind.Cloak });
        Bad("No kinds of hats.", new BodyRigAnchor { Slot = BodyRigAnchorSlot.Head, Kind = BodyRigItemKind.Tank });

        var cloth = Body();
        cloth.Parts[Torso].ClothFrom[0] = 5;
        Assert.That(BodyRigRules.Validate(cloth, BodyRigRules.Limits.Default), Is.EqualTo("wg-body-rig-error-invalid"), "There are four sides.");

        // What means nothing isn't stored.
        var tidy = Body();
        tidy.Anchors.Add(Anchor(BodyRigAnchorSlot.Hair, new BodyRigBox(0, 0, 5, 5), BodyRigOrder.Over, 0));
        tidy.Anchors[0].View[0] = 1;
        tidy.Anchors.Add(Anchor(BodyRigAnchorSlot.Back, default, BodyRigOrder.Top));
        Assert.That(BodyRigRules.Validate(tidy, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        Assert.That(BodyRigCodec.Encode(tidy, false)[4], Is.EqualTo(4), "Hair isn't an item, and a standing body has no order to undo.");
    }

    [Test]
    public void EditsKeepTheFitsRight()
    {
        BodyRigData Fitted()
        {
            var rig = Body();
            rig.Anchors.Add(Anchor(BodyRigAnchorSlot.Back, new BodyRigBox(20, 40, 10, 10, BodyRigHold.Left), BodyRigOrder.Under, Tip));
            rig.Animations.Add(new BodyRigAnimation { Frames = { new BodyRigFrame { Anchors = { Anchor(BodyRigAnchorSlot.Neck, default, BodyRigOrder.Over, Tail) } } } });
            return rig;
        }

        (int Back, int Neck) Beside(BodyRigData rig)
        {
            var neck = rig.Animations[0].Frames[0].Anchors[0];
            var back = rig.Anchors[0];
            return (back.Orders[0] == BodyRigOrder.None ? -1 : back.Beside[0], neck.Orders[0] == BodyRigOrder.None ? -1 : neck.Beside[0]);
        }

        var rig = Fitted();
        StudioBody.Remove(rig, Tail);
        Assert.That(Beside(rig), Is.EqualTo((1, -1)), "The tip moved up, and nothing is beside a part that is gone.");
        rig = Fitted();
        StudioBody.Reorder(rig, Tip, 0);
        Assert.That(Beside(rig), Is.EqualTo((0, 2)), "They go by their new places.");
        rig = Fitted();
        StudioBody.Merge(rig, Tip, Color.White, Color.White);
        Assert.That(Beside(rig), Is.EqualTo((1, 1)), "The tip is part of the tail.");

        // A box goes along with the frame to another canvas.
        rig = Fitted();
        StudioBody.Resize(rig, BodyRigRules.FrameSize);
        Assert.That(rig.Anchors[0].Boxes[0], Is.EqualTo(new BodyRigBox(4, 8, 10, 10, BodyRigHold.Left)), "Down with the canvas.");
        StudioBody.Resize(rig, BodyRigRules.MaxCanvas);
        Assert.That(rig.Anchors[0].Boxes[0], Is.EqualTo(new BodyRigBox(20, 40, 10, 10, BodyRigHold.Left)), "And up again.");
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");

        // Mirrored, a box holds the other side.
        var anchor = rig.Anchors[0];
        anchor.Mirror(rig.FrameX * 2 + BodyRigRules.FrameSize);
        Assert.That(anchor.Boxes[0], Is.EqualTo(new BodyRigBox(34, 40, 10, 10, BodyRigHold.Right)), "About the middle of the frame.");

        // A kind starts as the slot has it, and then goes its own way.
        var kind = StudioBody.Anchor(rig, BodyRigAnchorSlot.Back, -1, BodyRigItemKind.Duffel);
        kind.X[0] = 7;
        Assert.That(kind.Boxes[0], Is.EqualTo(anchor.Boxes[0]), "It starts in the same place.");
        Assert.That(anchor.X[0], Is.Zero, "The others stay.");
        var frame = rig.Animations[0].Frames[0];
        var scarf = StudioBody.FrameAnchor(frame, BodyRigAnchorSlot.Neck, -1, BodyRigItemKind.Scarf);
        Assert.That(scarf.Orders[0], Is.EqualTo(BodyRigOrder.Over), "In a frame too.");
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        Assert.That(frame.Anchors, Has.Count.EqualTo(2), "Both are kept.");
    }

    /// <summary>On a trunk that lies down the front of a garment goes along the back, and stays on it in a pose.</summary>
    [Test]
    public void ClothComesFromAnotherSide()
    {
        var human = new BodyRigHuman(BodyRigTestPixels.HumanSheets());
        var rig = new BodyRigData { Canvas = 64, FrameX = 16, FrameY = 32 };
        rig.Parts.Add(Part(rig, BodyRigKind.Torso, -1, 2, 10, 28, 10, 0));
        rig.Parts[0].WearAll(BodyRigWear.Torso);
        const int east = 2;
        const int outer = 1;

        // Each pixel of the garment tells which one it is: its side, column and row.
        byte[] Art(int facing)
        {
            var art = new byte[32 * 32 * 4];
            for (var i = 0; i < 32 * 32; i++)
            {
                (art[i * 4], art[i * 4 + 1], art[i * 4 + 2], art[i * 4 + 3]) = ((byte) (facing + 1), (byte) (i % 32), (byte) (i / 32), 255);
            }

            return art;
        }

        var plain = BodyRigBaker.Bake(rig, human, 1);
        Assert.That(plain.Sides, Is.All.Null, "Other bodies need no pictures.");

        rig.Parts[0].ClothFrom[east] = 1;
        rig.Parts[0].ClothTurn[east] = 1;
        var baked = BodyRigBaker.Bake(rig, human, 1);
        Assert.That(baked.Sides[outer], Is.Not.Null, "No map can do it.");
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < 64 * 64; i++)
            {
                var o = BodyRigRules.PixelIndex(64, f, i % 64, i / 64);
                if (f != east)
                    Assert.That(baked.Maps[outer][o + 3], Is.EqualTo(plain.Maps[outer][o + 3]), "The other facings are as they were.");
            }
        }

        var picture = BodyRigFabric.Paint(baked.Maps[outer], baked.Sides[outer], Art, false, 64);
        (int Side, int X, int Y) At(byte[] sheet, int x, int y)
        {
            var o = BodyRigRules.PixelIndex(64, east, 16 + x, 32 + y);
            Assert.That(sheet[o + 3], Is.EqualTo(255), $"Bare at {x}, {y}.");
            return (sheet[o] - 1, sheet[o + 1], sheet[o + 2]);
        }

        var hip = At(picture, 4, 15);
        var neck = At(picture, 27, 15);
        var back = At(picture, 15, 11);
        var belly = At(picture, 15, 18);
        Assert.Multiple(() =>
        {
            Assert.That(hip.Side, Is.Zero, "It is the front of the garment.");
            Assert.That(neck.Y, Is.LessThan(hip.Y - 3), "Its collar is towards the head.");
            Assert.That(Math.Abs(neck.X - hip.X), Is.LessThan(3), "It lies straight.");
            Assert.That(belly.X, Is.GreaterThan(back.X + 3), "Turned clockwise, its left edge is up.");
            Assert.That(human.Shown[0][neck.Y * 32 + neck.X], Is.Zero, "It is the torso's cloth.");
        });

        // In a frame the cloth goes with the part.
        var frame = new BodyRigFrame();
        frame.Ensure(0).X = new[] { 0, 0, 3, 0 };
        frame.Ensure(0).Y = new[] { 0, 0, -5, 0 };
        var posed = BodyRigBaker.Bake(rig, human, 1, frame);
        var moved = BodyRigFabric.Paint(posed.Maps[outer], posed.Sides[outer], Art, false, 64);
        foreach (var (x, y) in new[] { (4, 15), (15, 11), (15, 18), (24, 14) })
        {
            Assert.That(At(moved, x + 3, y - 5), Is.EqualTo(At(picture, x, y)), "The same cloth is on the same place of it.");
        }

        // A quarter turn within the same side needs no picture.
        rig.Parts[0].ClothFrom[east] = 0;
        Assert.That(BodyRigBaker.Bake(rig, human, 1).Sides, Is.All.Null, "A map does that.");
    }
}
