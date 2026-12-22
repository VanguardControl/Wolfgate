#nullable enable
using Content.Server._WG.AiCores;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._WG.AiCores;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Ghost;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.AiCores;

/// <summary>A ship's AI core breaks after enough damage and ghosts its AI; a station's core takes none.</summary>
[TestFixture]
[TestOf(typeof(WGAiCoreAlarmSystem))]
public sealed class WGShipAiCoreTest
{
    [Test]
    public async Task ShipCoreBreaksTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var session = pair.Player!;

        EntityUid core = default;
        EntityUid brain = default;
        await server.WaitPost(() =>
        {
            core = entMan.SpawnAttachedTo("PlayerStationAiVessel", map.GridCoords);
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetHeld(new Entity<StationAiCoreComponent?>(core, null), out brain), "The core spawned empty.");
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() =>
        {
            var take = new TakeGhostRoleEvent(session);
            entMan.EventBus.RaiseLocalEvent(brain, ref take);
            Assert.That(take.TookRole, "The AI ghost role couldn't be taken.");
        });
        await pair.RunTicksSync(5);

        // What used to be its whole health, then one short of the new value.
        await server.WaitPost(() => Damage(entMan, core, 100));
        await pair.RunTicksSync(5);
        await server.WaitPost(() =>
        {
            Assert.That(entMan.Deleted(core), Is.False, "A ship core broke at 100 damage.");
            Damage(entMan, core, 1299);
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() =>
        {
            Assert.That(entMan.Deleted(core), Is.False, "A ship core broke below 1400 damage.");
            Damage(entMan, core, 1);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(core), "A ship core survived 1400 damage.");
            Assert.That(entMan.Deleted(brain), "The destroyed core left its brain behind.");
            Assert.That(entMan.HasComponent<GhostComponent>(session.AttachedEntity), "The AI wasn't ghosted.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShipAndStationCoresTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            foreach (var proto in new[] { "PlayerStationAiVessel", "PlayerStationAiRedacted", "WGShipAiCoreTSFMC" })
            {
                var core = entMan.SpawnAttachedTo(proto, map.GridCoords);
                Assert.That(entMan.HasComponent<WGBreakableAiCoreComponent>(core) && entMan.HasComponent<DamageableComponent>(core),
                    $"{proto} can't be damaged.");
                entMan.DeleteEntity(core);
            }

            foreach (var proto in new[] { "PlayerStationAiTSFMC", "PlayerStationAiPDV", "PlayerStationAi", "WGLupercalAiCore" })
            {
                var core = entMan.SpawnAttachedTo(proto, map.GridCoords);
                Damage(entMan, core, 5000);
                Assert.That(entMan.HasComponent<DamageableComponent>(core), Is.False, $"{proto} can be damaged.");
                Assert.That(entMan.IsQueuedForDeletion(core), Is.False, $"{proto} broke.");
                entMan.DeleteEntity(core);
            }
        });

        await pair.CleanReturnAsync();
    }

    private static void Damage(IEntityManager entMan, EntityUid uid, int amount)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict["Blunt"] = FixedPoint2.New(amount);
        entMan.System<DamageableSystem>().TryChangeDamage(uid, damage, ignoreResistances: true);
    }
}
