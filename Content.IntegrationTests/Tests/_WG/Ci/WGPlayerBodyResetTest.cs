namespace Content.IntegrationTests.Tests._WG.Ci;

/// <summary>A test may leave the player in a body on its own map, which goes with the map. The next one still gets a player with a body.</summary>
[TestFixture]
public sealed class WGPlayerBodyResetTest
{
    [Test]
    public async Task ALostBodyDoesNotOutliveTheTest()
    {
        var round = new PoolSettings { Connected = true, DummyTicker = false };
        await using (var pair = await PoolManager.GetServerClient(round))
        {
            Assert.That(pair.CanFastRecycle(round), Is.True, "A pair nothing has happened to is cleaned as well.");

            var map = await pair.CreateTestMap();
            await pair.Server.WaitPost(() =>
                pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, pair.Server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords)));
            Assert.That(pair.CanFastRecycle(round), Is.False, "The next test gets a player in somebody else's body.");
            await pair.CleanReturnAsync();
        }

        // The pool checks for a body as it hands a pair out, whether it is the same one or another.
        await using var next = await PoolManager.GetServerClient(round);
        Assert.That(next.Player!.AttachedEntity, Is.Not.Null);
        await next.CleanReturnAsync();
    }
}
