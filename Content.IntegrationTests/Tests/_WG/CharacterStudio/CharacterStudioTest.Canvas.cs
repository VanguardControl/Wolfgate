using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.CharacterStudio;
using Content.Client._WG.CharacterStudio.UI;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Humanoid;
using Content.Client._WG.UserInterface.WindowPopout;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using SixLabors.ImageSharp.PixelFormats;
using Target = Content.Client._WG.CharacterStudio.UI.CharacterStudioWindow.Target;

namespace Content.IntegrationTests.Tests._WG.CharacterStudio;

// Picking and dragging on the canvas, the bar beside what is picked, the four small pictures and the strip of frames.
public sealed partial class CharacterStudioTest
{
    private CustomMarkingCanvas Canvas => Control<CustomMarkingCanvas>("_canvas");

    /// <summary>Where a pixel of the art is on the canvas control, in screen pixels, some way into it.</summary>
    private Vector2 OnCanvas(Vector2i pixel, float into = 0.5f)
    {
        return ((Vector2) pixel + new Vector2(into, into)) * (Canvas.PixelSize.X / (float) Canvas.Size);
    }

    private async Task Mouse(Vector2i pixel, BoundKeyState state, float into = 0.5f)
    {
        var canvas = Canvas;
        var at = OnCanvas(pixel, into);
        var screen = new ScreenCoordinates(canvas.GlobalPixelPosition + at, canvas.Window?.Id ?? default);
        await Client.DoGuiEvent(canvas, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state, screen, default, at / canvas.UIScale, at));
    }

    private async Task MoveTo(Vector2i pixel, float into = 0.5f)
    {
        await Client.WaitPost(() =>
        {
            var canvas = Canvas;
            var at = OnCanvas(pixel, into);
            var screen = new ScreenCoordinates(canvas.GlobalPixelPosition + at, canvas.Window?.Id ?? default);
            typeof(CustomMarkingCanvas).GetMethod("MouseMove", Private)!.Invoke(canvas, new object[]
            {
                new GUIMouseMoveEventArgs(default, canvas, screen.Position / canvas.UIScale, screen, at / canvas.UIScale, at),
            });
        });
    }

    private async Task ClickAt(Vector2i pixel)
    {
        await Mouse(pixel, BoundKeyState.Down);
        await Mouse(pixel, BoundKeyState.Up);
        await RunTicks(1);
    }

    private async Task DragOn(Vector2i from, Vector2i to)
    {
        await Mouse(from, BoundKeyState.Down);
        await MoveTo(to);
        await Mouse(to, BoundKeyState.Up);
        await RunTicks(1);
    }

    /// <summary>What draws at a pixel, top first, read off the body itself: parts by their depth, their order and their place in the list.</summary>
    private static List<int> PartsAt(BodyRigData body, int facing, Vector2i pixel)
    {
        return Enumerable.Range(0, body.Parts.Count)
            .Where(i => body.Parts[i].Pixels[BodyRigRules.PixelIndex(body.Canvas, facing, pixel.X, pixel.Y) + 3] != 0)
            .OrderByDescending(i => body.Parts[i].Depth[facing])
            .ThenByDescending(i => body.Parts[i].Order[facing])
            .ThenByDescending(i => i)
            .ToList();
    }

    private static IEnumerable<Vector2i> Pixels(int size)
    {
        return Enumerable.Range(0, size * size).Select(i => new Vector2i(i % size, i / size));
    }

    /// <summary>A click picks the part or marking on top at each pixel, in all four views, and hidden ones are passed over.</summary>
    [Test]
    public async Task ClicksPickWhatIsOnTop()
    {
        await Click("_customButton");
        await RunTicks(10);
        await OpenRoom(StudioRoom.Build, StudioTab.Shape);
        var body = Doc.Body!;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var facing = f;
            await Call("SetFacing", facing);
            await RunTicks(1);
            await Client.WaitAssertion(() =>
            {
                foreach (var pixel in Pixels(body.Canvas))
                {
                    Assert.That(_window.StackAt(pixel).Select(target => target.Layer), Is.EqualTo(PartsAt(body, facing, pixel).Select(StudioPick.Part)), $"View {facing}, {pixel}");
                }
            });

            // One pixel of each part that is on top somewhere.
            foreach (var group in Pixels(body.Canvas).Where(p => PartsAt(body, facing, p).Count > 0).GroupBy(p => PartsAt(body, facing, p)[0]))
            {
                await Pick(StudioPick.Body);
                await ClickAt(group.First());
                Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(group.Key)), $"View {facing}, {group.First()}");
                Assert.That(_window.Room, Is.EqualTo(StudioRoom.Build));
            }
        }

        Assert.That(Doc.Body, Is.SameAs(body), "Picking changes nothing.");
        await Call("SetFacing", 0);

        // Nothing there: the whole body.
        await ClickAt(Pixels(body.Canvas).First(p => PartsAt(body, 0, p).Count == 0));
        Assert.That(_window.Picked, Is.EqualTo(StudioPick.Body));

        // A marking in front, and one behind.
        var spot = Pixels(body.Canvas).First(p => PartsAt(body, 0, p).Count > 1);
        var art = new CustomMarkingArt(body.Canvas);
        art.SetPixel(0, 0, spot.X, spot.Y, new Rgba32(255, 0, 0, 255));
        await Click("_addMarking");
        await Click("_addMarking");
        var (over, under) = (Doc.Markings[0].Key, Doc.Markings[1].Key);
        await Client.WaitPost(() =>
        {
            Doc.EditMarking(over, m => m with { Art = art, Placement = CustomMarkingPlacement.Front });
            Doc.EditMarking(under, m => m with { Art = art.Clone(), Placement = CustomMarkingPlacement.Behind });
        });
        await OpenRoom(StudioRoom.Build, StudioTab.Shape);
        await Pick(StudioPick.Body);
        await Client.WaitAssertion(() =>
        {
            var stack = _window.StackAt(spot).Select(target => target.Layer).ToList();
            Assert.That(stack[0], Is.EqualTo(StudioPick.Marking(over)));
            Assert.That(stack[^1], Is.EqualTo(StudioPick.Marking(under)));
            Assert.That(stack, Has.Count.EqualTo(PartsAt(body, 0, spot).Count + 2));
        });

        // What is hidden can't be picked, whichever kind it is.
        var top = PartsAt(body, 0, spot);
        await Call("SetShown", StudioPick.Marking(over), false);
        await Call("SetShown", StudioPick.Part(top[0]), false);
        await ClickAt(spot);
        Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(top[1])));
        await Client.WaitAssertion(() => Assert.That(_window.StackAt(spot).Select(target => target.Layer),
            Has.None.EqualTo(StudioPick.Marking(over)).And.None.EqualTo(StudioPick.Part(top[0]))));
    }

    /// <summary>Clicking the same spot again goes on to what is under it, and round to the top again.</summary>
    [Test]
    public async Task ClickingAgainGoesDeeper()
    {
        await Click("_customButton");
        await RunTicks(10);
        await OpenRoom(StudioRoom.Build, StudioTab.Shape);
        var body = Doc.Body!;
        var spot = Pixels(body.Canvas).MaxBy(p => PartsAt(body, 0, p).Count);
        var stack = PartsAt(body, 0, spot);
        Assert.That(stack, Has.Count.GreaterThan(1), "Nothing lies over anything.");
        await Pick(StudioPick.Body);
        for (var i = 0; i < stack.Count * 2; i++)
        {
            await MoveTo(spot);
            Assert.That(_window.Over?.Layer, Is.EqualTo(StudioPick.Part(stack[i % stack.Count])), "What a click would pick is shown.");
            await ClickAt(spot);
            Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(stack[i % stack.Count])), $"Click {i + 1}");
        }

        // In Check and Animate it picks too, and stays there.
        foreach (var room in new[] { StudioRoom.Check, StudioRoom.Animate })
        {
            await OpenRoom(room);
            await Pick(StudioPick.Body);
            await OpenRoom(room);
            await ClickAt(spot);
            Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(stack[0])));
            Assert.That(_window.Room, Is.EqualTo(room));
        }

        // In Paint a click draws, and Ctrl+click picks.
        await OpenRoom(StudioRoom.Paint);
        await ClickAt(spot);
        Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(stack[0])));
        Assert.That(Doc.Body, Is.Not.SameAs(body), "It drew.");
        body = Doc.Body!;
        await Pick(StudioPick.Part(stack[0]));
        for (var i = 0; i < 3; i++)
        {
            await Call("OnStroke", new CustomMarkingStroke(spot, false, true, false, false, true));
            await Call("OnStrokeEnded");
            Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(stack[i % stack.Count])), $"Ctrl+click {i + 1}");
        }

        Assert.That(Doc.Body, Is.SameAs(body), "It picked and drew nothing.");
    }

    /// <summary>A press that doesn't move picks and moves nothing. A drag moves what it starts on, and never the old pick from elsewhere.</summary>
    [Test]
    public async Task DragsMoveWhatTheyStartOn()
    {
        await Click("_customButton");
        await RunTicks(10);
        await OpenRoom(StudioRoom.Build, StudioTab.Shape);
        await Client.WaitPost(() => Control<CheckBox>("_withAttached").Pressed = false);
        var body = Doc.Body!;
        var tops = Pixels(body.Canvas).Where(p => PartsAt(body, 0, p).Count > 0).GroupBy(p => PartsAt(body, 0, p)[0]).ToDictionary(g => g.Key, g => g.ToList());
        var old = tops.Keys.First();
        // Something else, where the old pick has nothing.
        var other = tops.First(pair => pair.Key != old && pair.Value.Exists(p => !PartsAt(body, 0, p).Contains(old)));
        var spot = other.Value.First(p => !PartsAt(body, 0, p).Contains(old));
        await Pick(StudioPick.Part(old));

        // The mouse shakes within the pixel.
        await Mouse(spot, BoundKeyState.Down, 0.4f);
        await MoveTo(spot, 0.6f);
        await Mouse(spot, BoundKeyState.Up, 0.6f);
        Assert.That(Doc.Body, Is.SameAs(body), "A click moved something.");
        Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(other.Key)));

        // Over the edge into the next pixel, but hardly any way.
        await Pick(StudioPick.Part(old));
        await Mouse(spot, BoundKeyState.Down, 0.95f);
        await MoveTo(spot + new Vector2i(1, 1), 0.05f);
        await Mouse(spot + new Vector2i(1, 1), BoundKeyState.Up, 0.05f);
        Assert.That(Doc.Body, Is.SameAs(body), "A shaky click moved something.");

        await Pick(StudioPick.Part(old));
        await DragOn(spot, spot + new Vector2i(0, 2));
        Assert.Multiple(() =>
        {
            Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(other.Key)), "A drag picks what it starts on.");
            Assert.That(Doc.Body!.Parts[old].Pixels, Is.EqualTo(body.Parts[old].Pixels), "The old pick was moved.");
            Assert.That(StudioBody.Centre(Doc.Body, other.Key, 0)!.Value.Y, Is.EqualTo(StudioBody.Centre(body, other.Key, 0)!.Value.Y + 2).Within(0.5f));
        });
        await Click("_undoButton");
        Assert.That(Doc.Body!.Parts[other.Key].Pixels, Is.EqualTo(body.Parts[other.Key].Pixels), "It is one step.");

        // The part picked is moved from under others.
        var deep = Pixels(body.Canvas).First(p => PartsAt(body, 0, p).Count > 1);
        var below = PartsAt(body, 0, deep)[1];
        await Pick(StudioPick.Part(below));
        await DragOn(deep, deep + new Vector2i(2, 0));
        Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(below)));
        Assert.That(Doc.Body!.Parts[PartsAt(body, 0, deep)[0]].Pixels, Is.EqualTo(body.Parts[PartsAt(body, 0, deep)[0]].Pixels));
        Assert.That(Doc.Body.Parts[below].Pixels, Is.Not.EqualTo(body.Parts[below].Pixels));
    }

    /// <summary>Items are picked by their samples and pins, and dragging one leaves the item picked before where it is.</summary>
    [Test]
    public async Task ItemsArePickedAndDragged()
    {
        await Click("_customButton");
        await RunTicks(10);
        await OpenRoom(StudioRoom.Dress, StudioTab.Items);
        await Call("PickAnchor", (BodyRigAnchorSlot.Back, -1));
        var canvas = Doc.Body!.Canvas;
        Target? target = null;
        var spot = Vector2i.Zero;
        await Client.WaitPost(() =>
        {
            var back = new Target(StudioPick.Body, (BodyRigAnchorSlot.Back, -1));
            foreach (var pixel in Pixels(canvas))
            {
                var stack = _window.StackAt(pixel);
                if (stack.Count == 0 || stack.Contains(back))
                    continue;

                (target, spot) = (stack[0], pixel);
                break;
            }
        });
        Assert.That(target?.Item, Is.Not.Null, "No item is found on the canvas.");
        var item = target!.Value.Item!.Value;

        await ClickAt(spot);
        Assert.That(Value("_pickedAnchor"), Is.EqualTo(item));
        Assert.That(Doc.Body!.Anchors, Is.Empty, "A click moved an item.");

        await Call("PickAnchor", (BodyRigAnchorSlot.Back, -1));
        await DragOn(spot, spot + new Vector2i(1, 1));
        Assert.That(Value("_pickedAnchor"), Is.EqualTo(item));
        Assert.That(Doc.Body!.GetAnchor(BodyRigAnchorSlot.Back), Is.Null, "The item picked before was moved.");
        Assert.That(Doc.Body.GetAnchor(item.Slot, item.Part)!.X[0], Is.EqualTo(1));
        await Click("_undoButton");
        Assert.That(Doc.Body!.GetAnchor(item.Slot, item.Part), Is.Null);
    }

    /// <summary>The bar stays inside the view and off what it is about, wherever that is.</summary>
    [Test]
    public void BarFindsRoom()
    {
        var bar = new Vector2(180, 34);
        foreach (var room in new[] { new Vector2(256, 256), new Vector2(400, 300), new Vector2(640, 420) })
        {
            for (var x = 0; x <= room.X - 20; x += 20)
            {
                for (var y = 0; y <= room.Y - 20; y += 20)
                {
                    foreach (var size in new[] { new Vector2(20, 20), new Vector2(80, 120), new Vector2(200, 60) })
                    {
                        var box = UIBox2.FromDimensions(new Vector2(x, y), size);
                        if (StudioCanvasHost.BarPlace(room, box, bar) is not { } place)
                            continue;

                        var shown = UIBox2.FromDimensions(place, bar);
                        Assert.That(shown.Left >= 0 && shown.Top >= 0 && shown.Right <= room.X && shown.Bottom <= room.Y, Is.True, $"{box} in {room}: {shown} sticks out.");
                        Assert.That(shown.Intersects(box), Is.False, $"{box} in {room}: {shown} covers it.");
                    }
                }
            }

            // Of the places there are it takes one that hides nothing.
            var middle = UIBox2.FromDimensions(room / 2 - new Vector2(10, 10), new Vector2(20, 20));
            var upper = UIBox2.FromDimensions(0, 0, room.X, middle.Top);
            var free = StudioCanvasHost.BarPlace(room, middle, bar, over => over.Intersects(upper) ? 1 : 0);
            Assert.That(free!.Value.Y, Is.GreaterThanOrEqualTo(middle.Top));

            // In a corner and at each edge there is a place for it.
            foreach (var corner in new[] { Vector2.Zero, new Vector2(room.X - 20, 0), new Vector2(0, room.Y - 20), room - new Vector2(20, 20) })
            {
                Assert.That(StudioCanvasHost.BarPlace(room, UIBox2.FromDimensions(corner, new Vector2(20, 20)), bar), Is.Not.Null);
            }

            Assert.That(StudioCanvasHost.BarPlace(room, UIBox2.FromDimensions(Vector2.Zero, room), bar), Is.Null, "It would cover what fills the view.");
        }
    }

    /// <summary>The bar is there for what is picked, does what the buttons beside Add do, and is gone while dragging and drawing.</summary>
    [Test]
    public async Task BarIsBesideWhatIsPicked()
    {
        await Click("_customButton");
        await RunTicks(10);
        await OpenRoom(StudioRoom.Build, StudioTab.Shape);
        var bar = Control<Control>("_bar");
        await Pick(StudioPick.Body);
        Assert.That(bar.Visible, Is.False);

        var hand = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Hand);
        await Pick(StudioPick.Part(hand));
        await RunTicks(2);
        Assert.That(bar.Visible, Is.True);
        await Client.WaitAssertion(() =>
        {
            var host = Control<StudioCanvasHost>("_canvasHost");
            var cell = Canvas.Width / Canvas.Size;
            var bounds = StudioBody.Bounds(Doc.Body!.Parts[hand].Pixels, Doc.Body.Canvas, 0)!.Value;
            var box = UIBox2.FromDimensions(Canvas.Position + (Vector2) bounds.TopLeft * cell, (Vector2) bounds.Size * cell);
            var place = UIBox2.FromDimensions(bar.Position, bar.Size);
            Assert.That(place.Intersects(box), Is.False);
            Assert.That(place.Left >= 0 && place.Top >= 0 && place.Right <= host.Width && place.Bottom <= host.Height, Is.True, $"{place} in {host.Size}");
        });

        // Gone while something is dragged, and back after.
        var pixel = Pixels(Doc.Body!.Canvas).First(p => PartsAt(Doc.Body, 0, p).Contains(hand));
        await Mouse(pixel, BoundKeyState.Down);
        await MoveTo(pixel + new Vector2i(0, 2));
        Assert.That(bar.Visible, Is.False);
        await Mouse(pixel + new Vector2i(0, 2), BoundKeyState.Up);
        await RunTicks(2);
        Assert.That(bar.Visible, Is.True);

        var parts = Doc.Body!.Parts.Count;
        await Click("_barCopy");
        Assert.That(Doc.Body!.Parts, Has.Count.EqualTo(parts + 1));
        await Click("_barRemove");
        Assert.That(Doc.Body!.Parts, Has.Count.EqualTo(parts));
        await Click("_undoButton");
        Assert.That(Doc.Body!.Parts, Has.Count.EqualTo(parts + 1), "Removing can be undone.");
        await Click("_undoButton");

        await Pick(StudioPick.Part(hand));
        await Click("_barPaint");
        await RunTicks(1);
        Assert.That(_window.Room, Is.EqualTo(StudioRoom.Paint));
        Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(hand)));
        Assert.That(bar.Visible, Is.False, "It is in the way of drawing.");
    }

    /// <summary>Each of the four pictures goes to the next setting of its view, says it in words, and is undone like any edit.</summary>
    [Test]
    public async Task FourPicturesSetTheDepth()
    {
        await Click("_customButton");
        await RunTicks(10);
        await OpenRoom(StudioRoom.Build, StudioTab.Shape);
        await OpenFolds();
        var part = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Arm);
        await Pick(StudioPick.Part(part));
        var four = Control<StudioFourViews>("_depth");
        BodyRigDepth[] Depths() => Doc.Body!.Parts[part].Depth;
        var before = Depths().ToArray();
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < 3; i++)
            {
                Assert.That(four.Setting(f), Is.EqualTo(Text($"wg-character-studio-depth-{Depths()[f].ToString().ToLowerInvariant()}")));
                var was = Depths().ToArray();
                await ClickControl(four.Cells[f]);
                Assert.That(Depths()[f], Is.EqualTo((BodyRigDepth) (((int) was[f] + 1) % 3)));
                Assert.That(Depths().Where((_, at) => at != f), Is.EqualTo(was.Where((_, at) => at != f)), "Another view changed.");
            }

            Assert.That(Depths(), Is.EqualTo(before), "Three clicks go round.");
        }

        await ClickControl(four.Cells[2]);
        await Click("_undoButton");
        Assert.That(Depths(), Is.EqualTo(before));
        Assert.That(four.Setting(2), Is.EqualTo(Text($"wg-character-studio-depth-{before[2].ToString().ToLowerInvariant()}")), "The words follow.");
    }

    /// <summary>A marking's place in each view goes round its choices, which are all said to their end under the picture.</summary>
    [Test]
    public async Task FourPicturesSetTheMarkingsPlaces()
    {
        await Click("_customButton");
        await Click("_addMarking");
        await OpenFolds();
        await RunTicks(5);
        var four = Control<StudioFourViews>("_places");
        CustomMarkingPlacement At(int facing) => Doc.Markings[0].PlacementAt(facing);
        var before = At(0);
        var seen = new HashSet<CustomMarkingPlacement>();
        for (var i = 0; i < CustomMarkingSides.Choices.Length; i++)
        {
            await ClickControl(four.Cells[2]);
            await RunTicks(3);
            seen.Add(At(2));
            Assert.That(At(0), Is.EqualTo(before), "Another view changed.");
            await Client.WaitAssertion(() =>
            {
                var lines = Descendants(four.Cells[2]).OfType<WolfgateTileCaption>().Single().Lines;
                Assert.That($"{lines.First} {lines.Second}".Trim(), Is.EqualTo(four.Setting(2)), "It is cut short.");
            });
        }

        Assert.That(seen, Is.EquivalentTo(CustomMarkingSides.Choices));
        Assert.That(At(2), Is.EqualTo(before));
        await Click("_undoButton");
        Assert.That(At(2), Is.Not.EqualTo(before));
    }

    /// <summary>In a window of its own the studio picks on the canvas and opens its menus and tooltips there.</summary>
    [Test]
    public async Task WorksPoppedOut()
    {
        await Click("_customButton");
        await RunTicks(10);
        await OpenRoom(StudioRoom.Build, StudioTab.Shape);
        var popouts = UiMan.GetUIController<WindowPopoutUIController>();
        await Client.WaitPost(() => popouts.Toggle(_window));
        await RunTicks(5);
        Assert.That(popouts.IsPoppedOut(_window), Is.True);
        Assert.That(_window.Root, Is.Not.SameAs(UiMan.RootControl));

        await Pick(StudioPick.Body);
        var body = Doc.Body!;
        var spot = Pixels(body.Canvas).First(p => PartsAt(body, 0, p).Count > 1);
        await ClickAt(spot);
        Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(PartsAt(body, 0, spot)[0])));
        await ClickAt(spot);
        Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(PartsAt(body, 0, spot)[1])));
        await RunTicks(2);
        Assert.That(Control<Control>("_bar").VisibleInTree, Is.True);

        var menu = Control<StudioMenu>("_showMenu");
        await ClickControl(menu);
        await RunTicks(2);
        await Client.WaitAssertion(() =>
        {
            Assert.That(menu.IsOpen, Is.True);
            Assert.That(menu.Items.Root, Is.SameAs(_window.Root), "It opened in the other window.");
        });
        await Client.WaitPost(() => menu.Close());

        await OpenRoom(StudioRoom.Animate);
        await Click("_makeMotion");
        await RunTicks(5);
        Assert.That(Control<StudioFrameStrip>("_poseRow").Buttons, Has.Count.EqualTo(2));
        await Client.WaitPost(() => popouts.Toggle(_window));
        await RunTicks(5);
        Assert.That(_window.Root, Is.SameAs(UiMan.RootControl));
        Assert.That(_window.IsOpen, Is.True);
    }

    /// <summary>A body's frames are added, removed, moved and timed in the strip, whose pictures are only made again when something changed.</summary>
    [Test]
    public async Task StripEditsFrames()
    {
        await Click("_customButton");
        await RunTicks(10);
        await OpenRoom(StudioRoom.Animate);
        await RunTicks(2);
        Assert.That(Control<Control>("_strip").VisibleInTree, Is.True);
        Assert.That(Control<Control>("_dollRow").Visible, Is.False, "The dolls are in the strip.");
        Assert.That(Control<Control>("_dolls4").VisibleInTree, Is.True);

        var strip = Control<StudioFrameStrip>("_poseRow");
        List<BodyRigFrame> Frames() => Doc.Body!.Frames(BodyRigTrigger.Walk)!;
        await Click("_makeMotion");
        await Click("_addPose");
        await Click("_addPose");
        Assert.That(Frames(), Has.Count.EqualTo(3));
        await Client.WaitPost(() => Doc.EditBody(body =>
        {
            var frames = body.Frames(BodyRigTrigger.Walk)!;
            for (var i = 0; i < frames.Count; i++)
            {
                frames[i].Time = 100 + i;
            }
        }));
        await Pick(StudioPick.Part(0));
        await RunTicks(20);
        Assert.That(strip.Buttons, Has.Count.EqualTo(4), "The standing body and three frames.");
        var drawn = strip.Drawn;
        Assert.That(drawn, Is.GreaterThanOrEqualTo(4));
        await RunTicks(20);
        Assert.That(strip.Drawn, Is.EqualTo(drawn), "Pictures are made though nothing changed.");

        // Clicked, a frame is picked. Dragged to the end over the one between, it is one step.
        await Client.WaitPost(() => strip.Press(0));
        Assert.That(Value("_pose"), Is.EqualTo(0));
        await Client.WaitPost(() =>
        {
            strip.DragTo(1);
            strip.DragTo(2);
            strip.LetGo();
        });
        await RunTicks(1);
        Assert.That(Frames().Select(frame => frame.Time), Is.EqualTo(new[] { 101, 102, 100 }));
        Assert.That(Value("_pose"), Is.EqualTo(2), "It stays picked.");
        await Click("_undoButton");
        Assert.That(Frames().Select(frame => frame.Time), Is.EqualTo(new[] { 100, 101, 102 }));

        // The standing body stays first.
        await Client.WaitPost(() =>
        {
            strip.Press(-1);
            strip.DragTo(2);
            strip.LetGo();
        });
        Assert.That(Value("_pose"), Is.EqualTo(-1));
        Assert.That(Frames().Select(frame => frame.Time), Is.EqualTo(new[] { 100, 101, 102 }));

        await Client.WaitPost(() => strip.Press(1));
        await Click("_removePose");
        Assert.That(Frames().Select(frame => frame.Time), Is.EqualTo(new[] { 100, 102 }));

        // Out of Animate the dolls are under the canvas again.
        await OpenRoom(StudioRoom.Build);
        Assert.That(Control<Control>("_strip").Visible, Is.False);
        Assert.That(Control<Control>("_dolls4").VisibleInTree, Is.True);
    }

    /// <summary>What is under the cursor is looked up from what was found before while nothing changed.</summary>
    [Test]
    public async Task HoveringIsCheap()
    {
        await Click("_customButton");
        await Client.WaitPost(() => Doc.EditBody(body =>
        {
            while (body.Parts.Count < 24)
            {
                StudioBody.Duplicate(body, body.Parts.Count - 1, name => name);
            }

            StudioBody.Resize(body, BodyRigRules.MaxCanvas);
        }));
        await OpenRoom(StudioRoom.Build, StudioTab.Shape);
        await Pick(StudioPick.Body);
        var size = Doc.Body!.Canvas;
        await MoveTo(new Vector2i(size / 2, size / 2));
        await Client.WaitAssertion(() =>
        {
            var changes = 0;
            Canvas.HoverChanged += () => changes++;
            var move = typeof(CustomMarkingCanvas).GetMethod("MouseMove", Private)!;
            var at = OnCanvas(new Vector2i(size / 2, size / 2));
            var screen = new ScreenCoordinates(Canvas.GlobalPixelPosition + at, default);
            for (var i = 0; i < 50; i++)
            {
                move.Invoke(Canvas, new object[] { new GUIMouseMoveEventArgs(default, Canvas, screen.Position, screen, at, at) });
            }

            Assert.That(changes, Is.Zero, "Moves within a pixel are looked up.");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var pixel in Pixels(size))
            {
                _window.StackAt(pixel);
            }

            TestContext.Out.WriteLine($"{watch.Elapsed.TotalMilliseconds / (size * size) * 1000:F1} us for each pixel on {Doc.Body.Parts.Count} parts of {size}");
            Assert.That(watch.Elapsed.TotalMilliseconds / (size * size), Is.LessThan(0.5), "A move of the cursor takes too long.");
        });
    }

    /// <summary>A menu's tooltips go beside it, or else under or over it, and never on it.</summary>
    [Test]
    public void TipsKeepOffTheMenu()
    {
        var screen = new Vector2(1280, 720);
        var tip = new Vector2(240, 60);
        foreach (var menu in new[]
                 {
                     UIBox2.FromDimensions(700, 60, 220, 300), UIBox2.FromDimensions(1050, 60, 220, 300),
                     UIBox2.FromDimensions(10, 400, 220, 300), UIBox2.FromDimensions(100, 60, 1100, 300),
                 })
        {
            foreach (var level in new[] { menu.Top, menu.Center.Y, menu.Bottom - 10 })
            {
                var shown = UIBox2.FromDimensions(StudioTips.Place(screen, menu, level, tip), tip);
                Assert.That(shown.Intersects(menu), Is.False, $"{shown} is on {menu}.");
                Assert.That(shown.Left >= 0 && shown.Top >= 0 && shown.Right <= screen.X && shown.Bottom <= screen.Y, Is.True, $"{shown} is off the screen.");
            }
        }
    }
}
