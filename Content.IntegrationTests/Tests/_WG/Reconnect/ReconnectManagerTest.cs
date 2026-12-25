using System.Linq;
using Content.Client._WG.Reconnect;
using Content.Client.Launcher;
using Content.Client.MainMenu;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Localization;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.Reconnect;

/// <summary>Which ends of a connection start the plan for rejoining, and what the connect screen says about them.</summary>
[TestFixture]
[TestOf(typeof(ReconnectManager))]
public sealed class ReconnectManagerTest
{
    // The shutdown reason is the engine's, with the flag that tells it from a kick.
    private static readonly (string Reason, bool Rejoins)[] Ends =
    [
        ("Connection timed out", true),
        ("Error in transfer socket", true),
        ("{\"reason\":\"Server shutting down: test\",\"redial\":true}", true),
        ("Server shutting down: says an admin", false),
        ("You have been kicked.", false),
        ("Another connection has been made with your account.", false),
        ("Disconnect command used.", false),
    ];

    [Test]
    public async Task OnlyALossStartsThePlan()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var plan = client.ResolveDependency<ReconnectManager>().Plan;
        var net = client.ResolveDependency<IClientNetManager>();

        foreach (var (reason, rejoins) in Ends)
        {
            Assert.That(plan.Active, Is.False, "the plan must end once the player is back in");
            await pair.Server.WaitPost(() => pair.Server.PlayerMan.Sessions.Single().Channel.Disconnect(reason));
            await pair.RunTicksSync(10);
            Assert.That(plan.Active, Is.EqualTo(rejoins), reason);

            await client.WaitPost(() => net.ClientConnect(null!, 0, null!));
            await pair.RunTicksSync(10);
        }

        Assert.That(plan.Active, Is.False);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AGhostKickIsNotALoss()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var manager = client.ResolveDependency<ReconnectManager>();
        var net = client.ResolveDependency<IClientNetManager>();

        await client.WaitPost(manager.StayOut);
        await pair.Server.WaitPost(() => pair.Server.PlayerMan.Sessions.Single().Channel.Disconnect("Connection timed out"));
        await pair.RunTicksSync(10);
        Assert.That(manager.Plan.Active, Is.False);

        await client.WaitPost(() => net.ClientConnect(null!, 0, null!));
        await pair.RunTicksSync(10);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LeftoverWindowsDontCoverTheScreen()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var net = client.ResolveDependency<IClientNetManager>();
        var states = client.ResolveDependency<IStateManager>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();

        DefaultWindow window = default!;
        LineEdit edit = default!;
        Control plain = default!;
        await client.WaitPost(() =>
        {
            window = new DefaultWindow();
            edit = new LineEdit { Text = "half a report" };
            window.Contents.AddChild(edit);
            window.OpenCentered();

            // The rules popup and the survey chip are no windows but sit among them.
            plain = new Control();
            ui.WindowRoot.AddChild(plain);
        });

        await pair.Server.WaitPost(() => pair.Server.PlayerMan.Sessions.Single().Channel.Disconnect("Connection timed out"));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            states.RequestStateChange<LauncherConnecting>().SetDisconnected();
            Assert.That(ui.WindowRoot.Children.Where(control => control.Visible), Is.Empty);
        });

        await client.WaitAssertion(() =>
        {
            states.RequestStateChange<MainScreen>();
            Assert.That(window.Visible, Is.True);
            Assert.That(plain.Visible, Is.True);
            Assert.That(edit.Text, Is.EqualTo("half a report"));
            window.Close();
            plain.Orphan();
        });

        await client.WaitPost(() => net.ClientConnect(null!, 0, null!));
        await pair.RunTicksSync(10);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheScreenExplainsTheEndWithACode()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var net = client.ResolveDependency<IClientNetManager>();
        var states = client.ResolveDependency<IStateManager>();
        var loc = client.ResolveDependency<ILocalizationManager>();

        foreach (var fault in Enum.GetValues<JoinFault>())
        {
            if (!JoinFaults.ShownAsWritten(fault))
                Assert.That(loc.HasString($"reconnect-fault-{fault}"), Is.True, $"{fault} has no sentence");
        }

        await pair.Server.WaitPost(() => pair.Server.PlayerMan.Sessions.Single().Channel.Disconnect("Connection timed out"));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var state = states.RequestStateChange<LauncherConnecting>();
            state.SetDisconnected();
            Assert.That(state.LastDisconnectReason, Does.Contain("WG-TIMEOUT"));
            Assert.That(state.LastDisconnectReason, Does.Contain("Connection timed out"), "helpers need the original text");
        });

        // Lets the screen draw its countdown.
        await pair.RunTicksSync(5);
        await client.WaitPost(() => net.ClientConnect(null!, 0, null!));
        await pair.RunTicksSync(10);
        await pair.CleanReturnAsync();
    }
}
