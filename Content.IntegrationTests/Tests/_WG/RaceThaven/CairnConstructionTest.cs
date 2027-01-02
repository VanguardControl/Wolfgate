#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.RaceThaven.Cairn;
using Robust.Shared.GameObjects;

#pragma warning disable RA0002 // reads the name on the stones

namespace Content.IntegrationTests.Tests._WG.RaceThaven;

/// <summary>A cairn is built from the crafting menu with one rock in hand and four beside it, and names its builder.</summary>
[TestOf(typeof(WGCairnSystem))]
public sealed class CairnConstructionTest : InteractionTest
{
    private const string Cairn = "WGThavenCairn";
    private const string BuilderName = "Give Thanks";

    protected override string PlayerPrototype => "WGThavenTestBuilder";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: InteractionTestMob
  id: WGThavenTestBuilder
  name: Give Thanks
  components:
  - type: WGCairnKeeper
";

    [Test]
    public async Task FiveRocksMakeACairn()
    {
        var rocks = new EntityUid[4];
        for (var i = 0; i < rocks.Length; i++)
        {
            rocks[i] = await SpawnEntity(ThavenTestKit.Rock, SEntMan.GetCoordinates(PlayerCoords));
        }

        await RunTicks(5);
        await StartConstruction(Cairn);
        await InteractUsing(ThavenTestKit.Rock);
        AssertPrototype(Cairn);
        AssertAnchored();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WGCairnComponent>(STarget!.Value).Builder, Is.EqualTo(BuilderName));
            foreach (var rock in rocks)
            {
                Assert.That(SEntMan.EntityExists(rock), Is.False, "a rock is left over");
            }
        });
    }
}
