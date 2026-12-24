#nullable enable
using Content.Shared._WG.MeleeCombat;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>What the heavy attack key does with two empty Oni hands, pressed by a player.</summary>
[TestFixture]
[TestOf(typeof(WGMeleeCombatSystem))]
public sealed class FistsTest : OniClientTest
{
    [Test]
    public async Task TheHeavyKeyThrows()
    {
        var target = await Person(1f);
        await Server.WaitPost(() => SEntMan.System<WGMeleeCombatSystem>().Expose(target, null, TimeSpan.FromSeconds(10)));
        await Tap(EngineKeyFunctions.UseSecondary);
        Assert.That(SEntMan.GetComponent<WGMeleeCombatantComponent>(SPlayer).WindupWeapon, Is.EqualTo(SPlayer), "the key shoved");
        await RunSeconds(2f);
        Assert.That(X(target), Is.InRange(2.5f, 4.2f), "they stayed where they were");
    }
}
