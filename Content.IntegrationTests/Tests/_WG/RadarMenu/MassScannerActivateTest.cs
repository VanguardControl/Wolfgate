#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.RadarMenu;

/// <summary>Activating a mass scanner that lies on the floor opens its screen, and activating it again closes it.</summary>
[TestFixture]
public sealed class MassScannerActivateTest : InteractionTest
{
    [Test]
    public async Task ActivatingAScannerOnTheFloorOpensItsScreen()
    {
        await SpawnTarget("HandHeldMassScanner");
        var toggle = SEntMan.System<ItemToggleSystem>();
        Assert.That(toggle.IsActivated(STarget!.Value), Is.False);

        await Activate();
        await RunTicks(5);
        Assert.That(IsUiOpen(RadarConsoleUiKey.Key), Is.True, "Activating the scanner didn't open its screen.");
        Assert.That(toggle.IsActivated(STarget.Value), Is.True, "The open scanner isn't switched on.");

        await Activate();
        await RunTicks(5);
        Assert.That(IsUiOpen(RadarConsoleUiKey.Key), Is.False, "Activating it again didn't close the screen.");
        Assert.That(toggle.IsActivated(STarget.Value), Is.False, "The scanner still drains its battery with its screen closed.");
    }

    /// <summary>The verb that switches it on without its screen is still there.</summary>
    [Test]
    public async Task TheToggleVerbStays()
    {
        await SpawnTarget("HandHeldMassScanner");
        await Server.WaitAssertion(() =>
        {
            var verbs = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(STarget!.Value, SPlayer, typeof(ActivationVerb));
            Assert.That(verbs, Has.Some.Matches<Verb>(verb => verb.Text == Loc.GetString("item-toggle-activate")));
        });
    }
}
