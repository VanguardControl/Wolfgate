#nullable enable
using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._WG.Augments;
using Content.Shared.Gravity;
using Content.Shared.Slippery;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>The magnetic soles hold a body to a grid without gravity only while they are on.</summary>
[TestFixture]
[TestOf(typeof(WGMagSolesSystem))]
public sealed class AugmentMagSolesTest
{
    [Test]
    public async Task SolesHoldWhileOn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var factory = server.ResolveDependency<IComponentFactory>();
        var gravity = server.System<SharedGravitySystem>();
        var soles = server.System<WGMagSolesSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            entities.EnsureComponent<GravityComponent>(map.Grid.Owner);
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(server.ProtoMan.Index<EntityPrototype>("WGAutosurgeonLeftMagSole")
                .TryComp<AutoSurgeonComponent>(out var surgeon, factory));
            Assert.That(server.System<AutoSurgeonSystem>().WgApplyUpgrade(mob, surgeon!));
            Assert.That(entities.TryGetComponent<WGMagSolesComponent>(mob, out var comp), "The soles weren't fitted.");
            Assert.That(comp!.ActionEntity, Is.Not.Null);
            Assert.That(comp.Enabled, Is.False);

            gravity.RefreshWeightless(mob);
            Assert.That(gravity.IsWeightless(mob), "Precondition: the grid has no gravity.");

            soles.SetEnabled((mob, comp), true);
            Assert.That(gravity.IsWeightless(mob), Is.False, "The soles don't hold.");
            var slip = new SlipAttemptEvent();
            entities.EventBus.RaiseLocalEvent(mob, slip);
            Assert.That(slip.NoSlip);

            soles.SetEnabled((mob, comp), false);
            Assert.That(gravity.IsWeightless(mob));
        });
        await pair.CleanReturnAsync();
    }
}
