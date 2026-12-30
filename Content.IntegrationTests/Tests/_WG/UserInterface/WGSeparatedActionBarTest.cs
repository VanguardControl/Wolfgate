#nullable enable
using System.Linq;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Client.UserInterface.Systems.Alerts.Widgets;
using Content.Shared.Actions;
using Content.Shared.CCVar;
using Robust.Client.State;
using Robust.Client.UserInterface;

namespace Content.IntegrationTests.Tests._WG.UserInterface;

/// <summary>On the separated chat screen a long action bar wraps before the alerts column, which draws over it.</summary>
[TestFixture]
[TestOf(typeof(SeparatedChatGameScreen))]
public sealed class WGSeparatedActionBarTest
{
    /// <summary>More than one row holds, so the bar runs to its limit.</summary>
    private const int Wakes = 40;

    [Test]
    public async Task ActionBarStopsShortOfTheAlerts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var states = client.ResolveDependency<IStateManager>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        await PoolManager.WaitUntil(client, () => states.CurrentState is GameplayState, 600);

        var layout = client.CfgMan.GetCVar(CCVars.UILayout);
        await client.WaitPost(() => client.CfgMan.SetCVar(CCVars.UILayout, nameof(ScreenType.Separated)));
        await server.WaitPost(() =>
        {
            var body = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var actions = server.System<SharedActionsSystem>();
            for (var i = 0; i < Wakes; i++)
            {
                actions.AddAction(body, "ActionWake");
            }

            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
        });
        await pair.RunTicksSync(20);
        await AssertClear("the body's own alerts");

        // A column that has wrapped its alerts is wider.
        await client.WaitPost(() => ui.ActiveScreen!.GetWidget<AlertsUI>()!.MinWidth = 300);
        await pair.RunTicksSync(5);
        await AssertClear("a wide alerts column");

        await client.WaitPost(() => client.CfgMan.SetCVar(CCVars.UILayout, layout));
        await pair.CleanReturnAsync();
        return;

        async Task AssertClear(string state)
        {
            await client.WaitAssertion(() =>
            {
                var screen = ui.ActiveScreen as SeparatedChatGameScreen;
                Assert.That(screen, Is.Not.Null, "the separated chat screen isn't up");
                var buttons = screen!.GetWidget<ActionsBar>()!.ActionsContainer.GetButtons().ToList();
                var alerts = screen.GetWidget<AlertsUI>()!;

                Assert.That(buttons, Has.Count.GreaterThanOrEqualTo(Wakes), "the bar doesn't hold the actions");
                Assert.That(buttons.Select(button => button.GlobalPosition.Y).Distinct().Count(), Is.GreaterThan(1),
                    "the bar never reached its limit");

                var covered = buttons.Count(button =>
                    button.GlobalPosition.X < alerts.GlobalPosition.X + alerts.Width &&
                    button.GlobalPosition.X + button.Width > alerts.GlobalPosition.X &&
                    button.GlobalPosition.Y < alerts.GlobalPosition.Y + alerts.Height &&
                    button.GlobalPosition.Y + button.Height > alerts.GlobalPosition.Y);
                Assert.That(covered, Is.Zero, $"Action buttons are under the alerts column with {state}.");
            });
        }
    }
}
