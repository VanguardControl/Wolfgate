#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.Server._WG.AiCockpit;
using Content.Server._WG.AiCoreCell;
using Content.Server._WG.AiStaff;
using Content.Server._WG.Cyborgs;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.AiCockpit;
using Content.Shared._WG.AiCoreCell;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Holopad;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using WGAiFindWindow = Content.Client._WG.AiCockpit.WGAiFindWindow;

namespace Content.IntegrationTests.Tests._WG.AiCockpit;

/// <summary>The help an AI has at hand: why a click is refused, Find, the free eye at the helm, and what staff can send it.</summary>
[TestFixture]
public sealed class WGAiCockpitTest
{
    private const string Console = "ComputerGunneryConsole";

    [Test]
    public async Task RefusalsSayWhyTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var answers = entMan.System<WGAiAnswerSystem>();
        var power = entMan.System<PowerReceiverSystem>();

        EntityUid brain = default, console = default, drydock = default, crate = default, theirs = default;
        await server.WaitPost(() =>
        {
            Floor(entMan, map, 40);
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            console = entMan.SpawnAttachedTo(Console, At(map, 3.5f));
            drydock = entMan.SpawnAttachedTo("WGComputerMobileDrydock", At(map, 32.5f));
            crate = entMan.SpawnAttachedTo("CrateGenericSteel", At(map, 5.5f));

            var maps = entMan.System<SharedMapSystem>();
            var other = maps.CreateGridEntity(map.MapId);
            entMan.System<SharedTransformSystem>().SetCoordinates(other, new EntityCoordinates(map.MapUid, new Vector2(0f, 20f)));
            maps.SetTile(other.Owner, other.Comp, Vector2i.Zero, map.Tile.Tile);
            theirs = entMan.SpawnAttachedTo(Console, new EntityCoordinates(other.Owner, new Vector2(0.5f, 0.5f)));
            power.SetNeedsPower(console, false);
            power.SetNeedsPower(drydock, false);
        });
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(answers.WhyNot(brain, console), Is.Null, "A click that works is refused in words.");
            Assert.That(answers.WhyNot(brain, crate), Is.EqualTo(WGAiRefusal.NeedsHands));
            Assert.That(answers.WhyNot(brain, drydock), Is.EqualTo(WGAiRefusal.NoCamera));
            Assert.That(answers.WhyNot(brain, theirs), Is.EqualTo(WGAiRefusal.OtherShip));
            Assert.That(answers.WhyNot(brain, entMan.GetComponent<TransformComponent>(brain).ParentUid), Is.Null, "An AI needs hands for its own core.");
            var hologram = entMan.SpawnAttachedTo("HolopadHologram", At(map, 4.5f));
            Assert.That(answers.WhyNot(brain, hologram), Is.EqualTo(WGAiRefusal.NeedsHands), "Somebody else's hologram has no answer.");
            entMan.GetComponent<HolopadHologramComponent>(hologram).LinkedEntity = brain;
            Assert.That(answers.WhyNot(brain, hologram), Is.Null, "An AI needs hands for its own hologram.");

            entMan.System<SharedStationAiSystem>().SetWhitelistEnabled((console, entMan.GetComponent<StationAiWhitelistComponent>(console)), false);
            Assert.That(answers.WhyNot(brain, console), Is.EqualTo(WGAiRefusal.WireCut));
            entMan.System<SharedStationAiSystem>().SetWhitelistEnabled((console, entMan.GetComponent<StationAiWhitelistComponent>(console)), true);
            power.SetNeedsPower(console, true);
            entMan.System<BatterySystem>().SetCharge(console, 0f); // a computer runs on its own battery for a while
        });
        await pair.RunTicksSync(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(answers.WhyNot(brain, console), Is.EqualTo(WGAiRefusal.NoPower));

            Assert.That(entMan.System<SharedStationAiSystem>().TryGetCore(brain, out var core), Is.True);
            entMan.System<SharedTransformSystem>().Unanchor(core.Owner);
            Assert.That(answers.WhyNot(brain, crate), Is.EqualTo(WGAiRefusal.CoreLoose), "A loose core isn't given as the reason.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An AI without power finds nothing, gets no answer to a click and no false alarm, until it has power again.</summary>
    [Test]
    public async Task AsleepAiHasNoHelpTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var answers = entMan.System<WGAiAnswerSystem>();
        var cells = entMan.System<WGAiCoreCellSystem>();
        var find = entMan.System<WGAiFindSystem>();
        var staff = entMan.System<WGAiStaffSystem>();
        var ui = entMan.System<SharedUserInterfaceSystem>();

        EntityUid brain = default, core = default, crate = default;
        WGAiFindSystem.Place machine = default;
        await server.WaitPost(() =>
        {
            Floor(entMan, map, 10);
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
            crate = entMan.SpawnAttachedTo("CrateGenericSteel", At(map, 5.5f));
            entMan.System<PowerReceiverSystem>().SetNeedsPower(entMan.SpawnAttachedTo(Console, At(map, 3.5f)), false);
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            entMan.System<WGAiAlarmSystem>().Look();
            machine = find.Find(brain, "computer").First();
            Assert.That(ui.TryOpenUi(brain, WGAiFindUiKey.Key, brain), Is.True);
            entMan.DeleteEntity(cells.CellOf(core)!.Value);
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGAiAsleepComponent>(brain), Is.True, "Precondition: the AI sleeps.");
            Assert.That(ui.IsUiOpen(brain, WGAiFindUiKey.Key), Is.False, "Find stays open over the sleep screen.");
            Assert.That(find.Find(brain, "computer"), Is.Empty);
            Assert.That(find.GoTo(brain, machine), Is.False);
            Assert.That(answers.WhyNot(brain, crate), Is.Null, "An AI that sleeps is told about something it clicks.");
            Assert.That(staff.FalseReading(brain, WGAiAlarmKind.Fire), Is.False, "An alarm reached an AI that sleeps.");

            var containers = entMan.System<SharedContainerSystem>();
            var cell = entMan.SpawnAttachedTo("PowerCellHyper", At(map, 1.5f));
            Assert.That(containers.Insert(cell, containers.GetContainer(core, WGAiCoreCellComponent.Slot)), Is.True);
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(find.Find(brain, "computer"), Is.Not.Empty, "Find didn't come back with the power.");
            Assert.That(answers.WhyNot(brain, crate), Is.EqualTo(WGAiRefusal.NeedsHands));
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Find lists machines that report, and people only while a camera shows them. Picking one moves the view.</summary>
    [Test]
    public async Task FindTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var find = entMan.System<WGAiFindSystem>();
        var transforms = entMan.System<SharedTransformSystem>();

        EntityUid brain = default, console = default, person = default, second = default;
        await server.WaitPost(() =>
        {
            Floor(entMan, map, 40);
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            console = entMan.SpawnAttachedTo(Console, At(map, 30.5f));
            entMan.System<PowerReceiverSystem>().SetNeedsPower(console, false);

            // Both stand there from the start, as a ship is searched for new machines only every 10 seconds.
            second = entMan.SpawnAttachedTo(Console, At(map, 26.5f));
            entMan.System<PowerReceiverSystem>().SetNeedsPower(second, false);
            person = entMan.SpawnAttachedTo("MobHuman", At(map, 3.5f));
            entMan.System<MetaDataSystem>().SetEntityName(person, "Zebediah Quill");
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            var consoles = entMan.GetComponent<MetaDataComponent>(console).EntityName;
            Assert.That(find.Find(brain, "computer").Any(place => place.Name == consoles), Is.True, "A machine isn't found by a word for its kind.");

            var machine = find.Find(brain, consoles).Single();
            Assert.That(machine.Count, Is.EqualTo(2), "Two of one name in one place don't share a row.");
            Assert.That(machine.Target, Is.EqualTo(second), "The row doesn't lead to the nearest.");
            Assert.That(machine.Distance, Is.GreaterThan(20f), "The distance isn't from the AI's view.");
            Assert.That(find.GoTo(brain, machine), Is.True);
            Assert.That(View(), Is.EqualTo(26.5f).Within(0.01f), "Find didn't move the view to the console.");

            var quill = find.Find(brain, "quill").Single();
            Assert.That(quill.Kind, Is.EqualTo(WGAiFoundKind.Person));
            transforms.SetCoordinates(person, At(map, 20.5f));
            Assert.That(find.GoTo(brain, quill), Is.False, "Find follows somebody who has left the cameras.");
            Assert.That(find.Find(brain, "quill"), Is.Empty, "Find names somebody no camera shows.");

            // From the other side the first is nearer.
            transforms.SetCoordinates(Eye(), At(map, 35.5f));
            var again = find.Find(brain, consoles).Single();
            Assert.That(again.Count, Is.EqualTo(2));
            Assert.That(again.Target, Is.EqualTo(console), "The row doesn't follow the view to the nearest.");

            // Picked again and again, the row goes round all of its machines, and its distance is measured anew.
            var rows = find.SearchFor(brain, consoles);
            Assert.That(rows.Single().Distance, Is.EqualTo(5f).Within(0.1f));
            foreach (var x in new[] { 30.5f, 26.5f, 30.5f })
            {
                Assert.That(find.Pick(brain, 0), Is.True);
                Assert.That(View(), Is.EqualTo(x).Within(0.01f), "Picking the row again doesn't lead to its next machine.");
                Assert.That(rows.Single().Distance, Is.LessThan(0.1f), "The distance is still the one from before the jump.");
            }

            entMan.DeleteEntity(second);
            Assert.That(find.Pick(brain, 0), Is.True, "A machine that is gone stops the row.");
            Assert.That(View(), Is.EqualTo(30.5f).Within(0.01f));
        });

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
        return;

        float View() => entMan.GetComponent<TransformComponent>(Eye()).LocalPosition.X;

        EntityUid Eye()
        {
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetCore(brain, out var core), Is.True);
            return core.Comp!.RemoteEntity!.Value;
        }
    }

    /// <summary>A name in Find starts at its first letter, ends in an ellipsis where it doesn't fit, and is whole in the tooltip.</summary>
    [Test]
    public async Task FindRowsKeepTheStartOfNamesTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            const string records = "station records computer";
            var names = new[] { "APC", records, "long-range advanced crew monitoring and cargo request computer of the port side" };
            using var window = new WGAiFindWindow();
            window.UpdateState(new WGAiFindState("computer",
                names.Select(name => new WGAiFound(WGAiFoundKind.Machine, name, "Engineering Storage", 12, 1)).ToList()));

            var usual = window.SetSize;
            var small = window.MinSize;
            Assert.That(Shown(window, usual, names)[records], Is.EqualTo(records), "The window is too narrow for a usual name.");
            Assert.That(Shown(window, small, names)[names[2]], Does.EndWith("…"), "Precondition: the longest name doesn't fit.");
        });
        await pair.CleanReturnAsync();
        return;

        static Dictionary<string, string> Shown(Control window, Vector2 size, string[] names)
        {
            window.SetSize = size;
            window.Measure(size);
            window.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));

            var shown = new Dictionary<string, string>();
            foreach (var button in Below(window).OfType<ContainerButton>())
            {
                if (button.ToolTip is not { } name || !names.Contains(name))
                    continue;

                var label = Below(button).OfType<Label>().Single();
                var text = label.Text!;
                shown[name] = text;
                if (text != name)
                {
                    Assert.That(text, Does.EndWith("…"));
                    Assert.That(name, Does.StartWith(text[..^1]), "A name doesn't start at its first letter.");
                }

                // A label wider than its place is cut on both sides, or at its end without a sign of it.
                var place = label.Size.X;
                label.ClipText = false;
                label.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
                Assert.That(label.DesiredSize.X, Is.GreaterThan(0f).And.LessThanOrEqualTo(place + 0.5f), $"\"{text}\" is cut.");
                label.ClipText = true;
            }

            Assert.That(shown.Keys, Is.EquivalentTo(names), "A row has no tooltip with its whole name.");
            return shown;
        }

        static IEnumerable<Control> Below(Control parent) => parent.Children.SelectMany(child => Below(child).Prepend(child));
    }

    /// <summary>The key gives an AI at the helm its view back, letting go pins it, and leaving the helm frees it for good.</summary>
    [Test]
    public async Task FreeEyeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var free = entMan.System<WGAiFreeEyeSystem>();
        var helms = entMan.System<ShuttleConsoleSystem>();

        await server.WaitAssertion(() =>
        {
            Floor(entMan, map, 10);
            var brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            var helm = entMan.SpawnAttachedTo("ComputerShuttle", At(map, 3.5f));
            Assert.That(free.Free(brain), Is.False, "The key does something away from the helm.");

            entMan.EnsureComponent<PilotComponent>(brain);
            helms.AddPilot(helm, brain, entMan.GetComponent<ShuttleConsoleComponent>(helm));
            Assert.That(entMan.HasComponent<RelayInputMoverComponent>(brain), Is.False, "Precondition: the helm pins the view.");

            entMan.GetComponent<PilotComponent>(brain).HeldButtons = ShuttleButtons.StrafeUp;
            Assert.That(free.Free(brain), Is.True);
            Assert.That(entMan.HasComponent<RelayInputMoverComponent>(brain), Is.True, "The view is still pinned.");
            Assert.That(entMan.GetComponent<InputMoverComponent>(brain).CanMove, Is.True);
            Assert.That(entMan.GetComponent<PilotComponent>(brain).HeldButtons, Is.EqualTo(ShuttleButtons.None), "The ship is still being steered.");

            free.Pin(brain);
            Assert.That(entMan.HasComponent<RelayInputMoverComponent>(brain), Is.False);
            Assert.That(entMan.GetComponent<InputMoverComponent>(brain).CanMove, Is.False);

            // Let go of out in space, the view comes back; let go of aboard, it stays.
            var transforms = entMan.System<SharedTransformSystem>();
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetCore(brain, out var core), Is.True);
            var eye = core.Comp!.RemoteEntity!.Value;
            transforms.SetCoordinates(eye, At(map, 6.5f));
            Assert.That(free.Free(brain), Is.True);
            transforms.SetCoordinates(eye, new EntityCoordinates(map.MapUid, new Vector2(0f, 50f)));
            free.Pin(brain);
            Assert.That(entMan.GetComponent<TransformComponent>(eye).Coordinates, Is.EqualTo(At(map, 6.5f)), "The view stays behind in space.");
            Assert.That(free.Free(brain), Is.True);
            transforms.SetCoordinates(eye, At(map, 8.5f));
            free.Pin(brain);
            Assert.That(entMan.GetComponent<TransformComponent>(eye).Coordinates, Is.EqualTo(At(map, 8.5f)), "A view aboard doesn't stay where it was let go of.");

            Assert.That(free.Free(brain), Is.True);
            helms.RemovePilot(brain);
            Assert.That(entMan.HasComponent<RelayInputMoverComponent>(brain), Is.True, "Leaving the helm with the key down lost the view.");
            Assert.That(entMan.GetComponent<InputMoverComponent>(brain).CanMove, Is.True);

            server.CfgMan.SetCVar(AiCockpitCVars.FreeEye, false);
            Assert.That(free.Free(brain), Is.False);
            server.CfgMan.SetCVar(AiCockpitCVars.FreeEye, true);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A false reading lands on the board of an AI with a player, and nothing reaches one without.</summary>
    [Test]
    public async Task StaffTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var staff = entMan.System<WGAiStaffSystem>();

        await server.WaitAssertion(() =>
        {
            Floor(entMan, map, 10);
            var brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            Assert.That(staff.Speak(brain, "ADS", "Hello."), Is.False, "Staff spoke to an AI nobody plays.");

            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
            entMan.System<WGAiAlarmSystem>().Look();
            Assert.That(staff.FalseReading(brain, WGAiAlarmKind.Fire), Is.True);
            var alarm = entMan.GetComponent<WGAiAlarmsComponent>(brain).Alarms.Single();
            Assert.That(alarm.Kind, Is.EqualTo(WGAiAlarmKind.Fire));
            Assert.That(alarm.At, Is.Null);

            Assert.That(staff.Speak(brain, "", "Hello."), Is.True);
            Assert.That(staff.Speak(brain, "ADS", "  "), Is.False, "An empty line was sent.");
            Assert.That(staff.Ring(brain), Is.True);
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await pair.CleanReturnAsync();
    }

    private static EntityCoordinates At(TestMapData map, float x) => new(map.Grid.Owner, new Vector2(x, 0.5f));

    private static void Floor(IEntityManager entMan, TestMapData map, int length)
    {
        for (var x = 0; x < length; x++)
        {
            entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
        }
    }
}
