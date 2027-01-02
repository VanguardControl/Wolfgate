#nullable enable
using System.Collections.Generic;
using System.Numerics;
using System.Linq;
using System.Threading.Tasks;
using Content.Client._WG.Surgery;
using Content.IntegrationTests.Fixtures;
using Content.Server._WG.Surgery;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared._Shitmed.Medical.Surgery.Tools;
using Content.Shared._WG.Surgery;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Standing;
using NUnit.Framework;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Surgery;

/// <summary>The operating computer's XAML loads on a real client and the computer opens it.</summary>
[TestFixture]
public sealed class SurgeryUiTest : GameTest
{
    [Test]
    public async Task OperatingComputerWindowLoads()
    {
        await Client.WaitPost(() =>
        {
            var window = new OperatingComputerWindow();
            Assert.That(window.Backdrop, Is.Not.Null);
            window.Close();
        });
    }

    [Test]
    public async Task SurgicalRadialLoads()
    {
        await Client.WaitPost(() =>
        {
            var menu = new SurgicalRadialMenu();
            var container = menu.FindControl<Content.Client.UserInterface.Controls.RadialContainer>("Main");
            Assert.That(container, Is.Not.Null);

            menu.Arrange(new Robust.Shared.Maths.UIBox2(0, 0, 450, 450));
            var menuCenter = menu.Size / 2f;
            var buttonCenter = menu.ContextualButton.Position + menu.ContextualButton.Size / 2f;
            var ringCenter = container!.Position + container.Size / 2f;

            Assert.That(buttonCenter.X, Is.EqualTo(menuCenter.X).Within(1f),
                "the close button is not horizontally centred.");
            Assert.That(buttonCenter.Y, Is.EqualTo(menuCenter.Y).Within(1f),
                "the close button is not vertically centred.");
            Assert.That(ringCenter.X, Is.EqualTo(menuCenter.X).Within(1f),
                "the ring is not centred in the window.");
            Assert.That(ringCenter.Y, Is.EqualTo(menuCenter.Y).Within(1f),
                "the ring is not centred in the window.");
            menu.Close();
        });
    }

    [Test]
    public async Task ServerSelectionWindowPopulates()
    {
        await Client.WaitPost(() =>
        {
            var window = new OperatingComputerServerWindow();
            window.Populate(new[] { 2, 5 }, new[] { "Alpha", "Beta" }, 5);

            var labels = new List<Label>();
            Collect(window.Contents, labels, new List<Button>());
            Assert.That(labels.Any(label => label.Text?.Contains("Alpha") == true), Is.True);
            Assert.That(labels.Any(label => label.Text?.Contains("Beta") == true), Is.True);
            window.Close();
        });
    }

    [Test]
    public async Task EveryRadialIconResolves()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<Robust.Shared.Prototypes.IPrototypeManager>();
            var sprites = Client.EntMan.System<Robust.Client.GameObjects.SpriteSystem>();
            foreach (var operation in prototypes.EnumeratePrototypes<SurgicalOperationPrototype>())
            {
                if (operation.Icon != null)
                    Assert.DoesNotThrow(() => sprites.Frame0(operation.Icon), $"{operation.ID} icon does not resolve.");
                if (operation.OverlayIcon != null)
                    Assert.DoesNotThrow(() => sprites.Frame0(operation.OverlayIcon),
                        $"{operation.ID} overlay icon does not resolve.");
            }
        });
    }

    [Test]
    public async Task OperatingComputerOpens()
    {
        var map = await Pair.CreateTestMap();
        EntityUid computer = default;
        EntityUid table = default;
        EntityUid patient = default;
        await Server.WaitPost(() =>
        {
            table = Server.EntMan.SpawnAttachedTo("OperatingTable", map.GridCoords);
            computer = Server.EntMan.SpawnAttachedTo("WGOperatingComputer",
                map.GridCoords.Offset(new Vector2(1, 0)));
            patient = Server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            if (ServerSession is { } session)
                Server.PlayerMan.SetAttachedEntity(session, patient);
            Assert.That(Server.EntMan.System<SharedBuckleSystem>().TryBuckle(patient, null, table), Is.True);

            var ev = new ActivateInWorldEvent(patient, computer, true);
            Server.EntMan.EventBus.RaiseLocalEvent(computer, ev);

            var ui = Server.EntMan.System<Robust.Shared.GameObjects.SharedUserInterfaceSystem>();
            Assert.That(Server.EntMan.HasComponent<Robust.Shared.GameObjects.UserInterfaceComponent>(computer),
                Is.True, "the computer has no UserInterface component.");
            var comp = Server.EntMan.GetComponent<Robust.Shared.GameObjects.UserInterfaceComponent>(computer);
            var field = typeof(Robust.Shared.GameObjects.UserInterfaceComponent).GetField("Interfaces",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var dict = field?.GetValue(comp) as System.Collections.IDictionary;
            Assert.That(dict, Is.Not.Null);
            Assert.That(dict!.Contains(OperatingComputerUiKey.Key), Is.True,
                "the prototype did not register the operating computer interface key.");
            Assert.That(ui.IsUiOpen(computer, OperatingComputerUiKey.Key, patient), Is.True,
                "the server did not open the interface.");
        });

        await RunTicksSync(60);
        await Pair.RunUntilSynced();

        var clientComputer = Pair.ToClientUid(computer);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.EntMan.EntityExists(clientComputer), Is.True, "the computer never reached the client.");
            Assert.That(Client.EntMan.System<Robust.Shared.GameObjects.SharedUserInterfaceSystem>()
                .TryGetOpenUi<OperatingComputerBui>(clientComputer, OperatingComputerUiKey.Key, out var bui), Is.True,
                "the operating computer did not open its window.");
            Assert.That(bui!.CurrentState, Is.Not.Null);
            Assert.That(bui.CurrentState!.Operations, Is.Not.Empty,
                "the computer sent an empty operation catalog.");
            Assert.That(bui.CurrentState.Operations.Any(operation => operation.ShowAsNext), Is.True,
                "the computer sent no possible operations for the patient.");
        });
    }

    [Test]
    public async Task OperatingComputerRendersSurgeryState()
    {
        var map = await Pair.CreateTestMap();
        EntityUid computer = default;
        EntityUid patient = default;

        await Server.WaitAssertion(() =>
        {
            var table = Server.EntMan.SpawnAttachedTo("OperatingTable", map.GridCoords);
            computer = Server.EntMan.SpawnAttachedTo("WGOperatingComputer",
                map.GridCoords.Offset(new Vector2(1, 0)));
            patient = Server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            if (ServerSession is { } session)
                Server.PlayerMan.SetAttachedEntity(session, patient);
            Assert.That(Server.EntMan.System<SharedBuckleSystem>().TryBuckle(patient, null, table), Is.True);

            var body = Server.EntMan.System<SharedBodySystem>();
            foreach (var (id, part) in body.GetBodyChildren(patient))
            {
                if (part.PartType == BodyPartType.Torso)
                    Server.EntMan.AddComponent<IncisionOpenComponent>(id);
            }

            Server.EntMan.EventBus.RaiseLocalEvent(computer, new ActivateInWorldEvent(patient, computer, true));
        });

        await RunTicksSync(60);
        await Pair.RunUntilSynced();

        var clientComputer = Pair.ToClientUid(computer);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.EntMan.System<Robust.Shared.GameObjects.SharedUserInterfaceSystem>()
                .TryGetOpenUi<OperatingComputerBui>(clientComputer, OperatingComputerUiKey.Key, out var bui), Is.True,
                "the operating computer did not open its window.");
            Assert.That(bui!.CurrentWindow, Is.Not.Null);

            var labels = new List<Label>();
            var buttons = new List<Button>();
            Collect(bui.CurrentWindow!.Body, labels, buttons);

            var labelText = string.Join(" | ", labels.Select(label => label.Text));
            var buttonText = string.Join(" | ", buttons.Select(button => button.Text));

            var stateLabels = labels.Where(label => label.Text?.Contains("Skin is cut") == true).ToList();
            Assert.That(stateLabels, Is.Not.Empty,
                $"the patient state is not rendered. Labels: {labelText}");
            Assert.That(stateLabels.Any(label => label.Size.X > 4f), Is.True,
                $"the patient state label was laid out with no width. Sizes: {string.Join(", ", stateLabels.Select(label => label.Size))}");

            var operationButtons = buttons
                .Where(button => button.Text?.Contains("retract skin", StringComparison.OrdinalIgnoreCase) == true)
                .ToList();
            Assert.That(operationButtons, Is.Not.Empty,
                $"the next operations are not rendered. Buttons: {buttonText}");
            Assert.That(operationButtons.Any(button => button.Size.Y > 4f), Is.True,
                $"the next operation button was laid out with no height. Sizes: {string.Join(", ", operationButtons.Select(button => button.Size))}");
            Assert.That(operationButtons.Any(button => button.Label.Size.X > 4f), Is.True,
                $"the next operation text was laid out with no width. Sizes: {string.Join(", ", operationButtons.Select(button => button.Label.Size))}");
        });
    }

    private static void Collect(Control control, List<Label> labels, List<Button> buttons)
    {
        foreach (var child in control.Children)
        {
            if (child is Label label)
                labels.Add(label);
            if (child is Button button)
                buttons.Add(button);
            Collect(child, labels, buttons);
        }
    }

    [Test]
    public async Task OrganSelectionWindowLoads()
    {
        await Client.WaitPost(() =>
        {
            var window = new OrganSelectionWindow();
            window.SetOptions(new SurgicalOrganSelectState
            {
                Options =
                {
                    new SurgicalOrganOption { Name = "Remove heart" },
                    new SurgicalOrganOption { Name = "Remove liver" },
                },
            });

            Assert.That(window.Options.ChildCount, Is.EqualTo(2));
            window.Close();
        });
    }

    [Test]
    public async Task OperatingComputerShowsOpenedIncision()
    {
        var map = await Pair.CreateTestMap();
        EntityUid computer = default;
        EntityUid patient = default;

        await Server.WaitAssertion(() =>
        {
            var table = Server.EntMan.SpawnAttachedTo("OperatingTable", map.GridCoords);
            computer = Server.EntMan.SpawnAttachedTo("WGOperatingComputer",
                map.GridCoords.Offset(new Vector2(1, 0)));
            patient = Server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            if (ServerSession is { } session)
                Server.PlayerMan.SetAttachedEntity(session, patient);
            Assert.That(Server.EntMan.System<SharedBuckleSystem>().TryBuckle(patient, null, table), Is.True);

            // Open the chest, as a surgeon would before the computer is opened.
            var body = Server.EntMan.System<SharedBodySystem>();
            var incised = false;
            foreach (var (id, part) in body.GetBodyChildren(patient))
            {
                if (part.PartType != BodyPartType.Torso)
                    continue;

                Server.EntMan.AddComponent<IncisionOpenComponent>(id);
                incised = true;
            }

            Assert.That(incised, Is.True, "the human has no torso part to incise.");

            var ev = new ActivateInWorldEvent(patient, computer, true);
            Server.EntMan.EventBus.RaiseLocalEvent(computer, ev);
        });

        await RunTicksSync(60);
        await Pair.RunUntilSynced();

        var clientComputer = Pair.ToClientUid(computer);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.EntMan.System<Robust.Shared.GameObjects.SharedUserInterfaceSystem>()
                .TryGetOpenUi<OperatingComputerBui>(clientComputer, OperatingComputerUiKey.Key, out var bui), Is.True,
                "the operating computer did not open its window.");

            var state = bui!.CurrentState;
            Assert.That(state, Is.Not.Null);
            Assert.That(state!.HasPatient, Is.True, "the computer did not find the patient.");
            Assert.That(state.SurgeryState, Has.Some.Contains("Skin is cut"),
                "the opened incision is not reported.");
            Assert.That(state.Operations.Where(operation => operation.ShowAsNext).Select(operation => operation.Id),
                Has.Some.EqualTo("WGRetractSkin"),
                "retracting the skin is not offered after the incision.");
        });
    }

    [Test]
    public async Task OrganPickerDoesNotCloseTheInterfaceWhileOpening()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            patient = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            if (ServerSession is { } session)
                Server.PlayerMan.SetAttachedEntity(session, patient);

            entMan.System<StandingStateSystem>().Down(patient, playSound: false, dropHeldItems: false);
            var torso = entMan.System<SharedBodySystem>()
                .GetBodyChildrenOfType(patient, BodyPartType.Torso).First().Id;
            entMan.EnsureComponent<IncisionOpenComponent>(torso);
            entMan.EnsureComponent<SkinRetractedComponent>(torso);
            entMan.EnsureComponent<BleedersClampedComponent>(torso);
            entMan.EnsureComponent<RibcageSawedComponent>(torso);
            entMan.EnsureComponent<RibcageOpenComponent>(torso);
            entMan.EnsureComponent<InternalBleedersClampedComponent>(torso);
            entMan.System<SurgicalSiteSystem>().Recalculate(torso);
            var crowbar = entMan.SpawnAttachedTo("Crowbar", map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(patient, crowbar, checkActionBlocker: false),
                Is.True, "the surgeon could not hold the crowbar.");

            var ui = entMan.System<Robust.Shared.GameObjects.SharedUserInterfaceSystem>();
            Assert.That(ui.TryOpenUi(patient, SurgeryUIKey.Key, patient), Is.True,
                "MobHuman does not expose the surgery interface.");
        });

        await RunTicksSync(60);
        await Pair.RunUntilSynced();

        await Server.WaitAssertion(() =>
        {
            var ui = Server.EntMan.System<Robust.Shared.GameObjects.SharedUserInterfaceSystem>();
            Assert.That(ui.TryGetUiState<SurgicalOrganSelectState>(patient, SurgeryUIKey.Key, out _), Is.False,
                "the organ picker state must not be broadcast on the shared patient entity.");
        });

        var clientPatient = Pair.ToClientUid(patient);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.EntMan.System<Robust.Shared.GameObjects.SharedUserInterfaceSystem>()
                .TryGetOpenUi<SurgicalRadialBui>(clientPatient, SurgeryUIKey.Key, out var bui), Is.True,
                "the organ picker closed the surgery interface.");
            var organWindow = bui!.OrganWindow;
            Assert.That(organWindow, Is.Not.Null, "the organ picker window did not open.");
            Assert.Multiple(() =>
            {
                Assert.That(organWindow!.IsOpen, Is.True, "the organ picker window is not open.");
                Assert.That(organWindow.Visible, Is.True, "the organ picker window is hidden.");
                Assert.That(organWindow.Options.ChildCount, Is.GreaterThan(0),
                    "the organ picker opened with no organs to choose.");
            });
        });
    }
}
