#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._WG.RoundSetup;
using Content.Shared._WG.RoundSetup;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

public sealed partial class RoundSetupUiTest
{
    /// <summary>A crew with late join closed shows "Join as rank" greyed with the reason, as the server refuses it.</summary>
    [Test]
    public async Task AClosedCrewGreysJoinAsRank()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        WGRoundSetupWindow window = null!;
        await pair.Client.WaitPost(() =>
        {
            window = new WGRoundSetupWindow();
            window.FitTo(new Vector2(1120, 780));
            window.OpenCentered();
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));

        // Sent as the server's own state, so no company or running crew has to be built for one button.
        var lobby = new WGRoundSetupLobby
        {
            Id = 1, Title = "Closed crew", Scenario = WGRoundScenario.Ship, Started = true, AllowLateJoin = false,
            Access = WGLobbyAccess.Public, LiveJoin = true, CanJoinAsRank = true,
        };
        var state = new WGRoundSetupState { InRound = true, CanJoinLive = true, CompanyRank = "Owner", Lobbies = new[] { lobby } };
        await pair.Server.WaitPost(() => pair.Server.EntMan.EntityNetManager!.SendSystemNetworkMessage(state, pair.Player!.Channel));
        await pair.RunTicksSync(5);

        await pair.Client.WaitAssertion(() =>
        {
            window.ShowLobby(lobby.Id);
            var text = Loc.GetString("wg-round-setup-join-as-rank", ("rank", "Owner"));
            var join = Descendants(window).OfType<Button>().Single(button => button.Text == text);
            Assert.That(join.Disabled, Is.True, "A closed crew offered to take the player as their rank.");
            Assert.That(join.ToolTip, Is.EqualTo(Loc.GetString("wg-round-setup-latejoin-closed")));
            window.Close();
        });
        await pair.CleanReturnAsync();
    }
}
