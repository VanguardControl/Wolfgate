#nullable enable
using System.Numerics;
using Content.Client._WG.UserInterface.WindowPopout;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;

namespace Content.IntegrationTests.Tests._WG.UserInterface;

/// <summary>A window that was popped out opens in the game where it is told to, and not pushed off the screen.</summary>
[TestFixture]
[TestOf(typeof(WolfgatePopoutWindow))]
public sealed class WGWindowPopoutTest
{
    // The engine puts a window a few pixels higher the first time, before it has been laid out.
    private const float Slack = 10;

    [Test]
    public async Task AWindowClosedWhilePoppedOutOpensInItsPlaceAgain()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var popouts = client.ResolveDependency<IUserInterfaceManager>().GetUIController<WindowPopoutUIController>();
        var place = new Vector2(400, 200);
        DefaultWindow window = default!;

        await client.WaitPost(() =>
        {
            window = new DefaultWindow { Title = "Radar", SetSize = new Vector2(300, 200) };
            window.Open(place);
        });
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() => AssertInPlace("On its first opening"));

        // Twice, because a shift would add up.
        for (var i = 0; i < 2; i++)
        {
            await client.WaitPost(() => popouts.Toggle(window));
            await pair.RunTicksSync(5);
            await client.WaitPost(() =>
            {
                Assert.That(popouts.IsPoppedOut(window), Is.True);
                window.Close();
            });
            await pair.RunTicksSync(5);
            await client.WaitPost(() =>
            {
                Assert.That(popouts.IsPoppedOut(window), Is.False);
                window.Open(place);
            });
            await pair.RunTicksSync(5);
            await client.WaitAssertion(() => AssertInPlace("After closing it popped out"));
        }

        await client.WaitPost(() => window.Close());
        await pair.CleanReturnAsync();

        void AssertInPlace(string when)
        {
            Assert.Multiple(() =>
            {
                Assert.That(window.Position.X, Is.EqualTo(place.X).Within(Slack), when);
                Assert.That(window.Position.Y, Is.EqualTo(place.Y).Within(Slack), when);
                Assert.That(window.Size, Is.EqualTo(new Vector2(300, 200)), when);
            });
        }
    }
}
