#nullable enable
using System.Linq;
using Content.Server._WG.LazyActions;
using Content.Server.Light.EntitySystems;
using Content.Shared.Actions;
using Content.Shared.CombatMode;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Speech.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.LazyActions;

/// <summary>Bodies and lights go without action entities until a player could use them, and then have all of them.</summary>
[TestFixture]
[TestOf(typeof(WGLazyActionsSystem))]
public sealed class LazyActionsTest
{
    /// <summary>A body gets its actions as a player takes it, showing what it is doing at that moment.</summary>
    [Test]
    public async Task ABodyGetsItsActionsWithItsPlayer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var before = server.PlayerMan.Sessions.Single().AttachedEntity;

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGLazyActionsCVars.Enabled, true);
            var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var combat = entMan.GetComponent<CombatModeComponent>(body);
            var vocal = entMan.GetComponent<VocalComponent>(body);
            Assert.That(entMan.HasComponent<ActionsComponent>(body), Is.True, "the body can't hold actions");
            Assert.That(combat.CombatToggleActionEntity, Is.Null);
            Assert.That(vocal.ScreamActionEntity, Is.Null);

            server.System<SharedCombatModeSystem>().SetInCombatMode(body, true);
            var session = server.PlayerMan.Sessions.Single();
            server.PlayerMan.SetAttachedEntity(session, body);

            var held = entMan.GetComponent<ActionsComponent>(body).Actions;
            Assert.That(combat.CombatToggleActionEntity, Is.Not.Null, "no combat mode action");
            Assert.That(vocal.ScreamActionEntity, Is.Not.Null, "no scream action");
            Assert.That(held, Does.Contain(combat.CombatToggleActionEntity!.Value));
            Assert.That(held, Does.Contain(vocal.ScreamActionEntity!.Value));
            Assert.That(server.System<SharedActionsSystem>().TryGetActionData(combat.CombatToggleActionEntity, out var action), Is.True);
            Assert.That(action!.Toggled, Is.True, "the button says the body isn't fighting");

            // Leaving and coming back gives nothing twice.
            var count = held.Count;
            server.PlayerMan.SetAttachedEntity(session, null);
            server.PlayerMan.SetAttachedEntity(session, body);
            Assert.That(held, Has.Count.EqualTo(count));

            server.PlayerMan.SetAttachedEntity(session, before);
            entMan.DeleteEntity(body);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A light's toggle comes with picking it up, and shows whether the light is on.</summary>
    [Test]
    public async Task ALightGetsItsToggleInHand()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var actions = server.System<SharedActionsSystem>();
        var hands = server.System<SharedHandsSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGLazyActionsCVars.Enabled, true);
            var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            var lantern = entMan.SpawnAttachedTo("FlashlightLantern", map.GridCoords);
            var light = entMan.GetComponent<HandheldLightComponent>(lantern);
            Assert.That(light.ToggleActionEntity, Is.Null);
            Assert.That(light.SelfToggleActionEntity, Is.Null);
            Assert.That(server.System<HandheldLightSystem>().TurnOn(body, (lantern, light)), Is.True);
            Assert.That(hands.TryPickupAnyHand(body, lantern), Is.True);
            Assert.That(actions.TryGetActionData(light.ToggleActionEntity, out var toggle), Is.True, "no toggle for the lantern");
            Assert.That(toggle!.Toggled, Is.True, "the button says the lantern is off");
            Assert.That(toggle.AttachedEntity, Is.EqualTo(body));

            var pda = entMan.SpawnAttachedTo("PassengerPDA", map.GridCoords);
            var flashlight = entMan.GetComponent<UnpoweredFlashlightComponent>(pda);
            Assert.That(flashlight.ToggleActionEntity, Is.Null);
            server.System<UnpoweredFlashlightSystem>().SetLight((pda, flashlight), true, quiet: true);
            Assert.That(hands.TryPickupAnyHand(body, pda), Is.True);
            Assert.That(actions.TryGetActionData(flashlight.ToggleActionEntity, out toggle), Is.True, "no toggle for the PDA");
            Assert.That(toggle!.Toggled, Is.True, "the button says the PDA's light is off");

            entMan.DeleteEntity(body);
        });

        await pair.CleanReturnAsync();
    }
}
