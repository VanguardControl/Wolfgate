#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Stasis;
using Content.Server._WG.Wolfmed.Wounds;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Keep: a limb or a body goes no further off while it lasts. It isn't for the living, or for what is past saving.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicKeepSystem))]
public sealed class WGPsionicKeepTest : WolfmedGameTest
{
    [Test]
    public async Task KeepStopsTheClockOnALimb()
    {
        var map = await CreateTestMap();
        EntityUid kept = default, left = default;

        await Server.WaitAssertion(() =>
        {
            var psion = Psion(map);
            var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            kept = Part(body, BodyPartType.Arm, BodyPartSymmetry.Left);
            left = Part(body, BodyPartType.Arm, BodyPartSymmetry.Right);
            var graph = SEntMan.System<WolfmedBodySystem>();
            Assert.That(graph.TryDetachPart(kept) && graph.TryDetachPart(left));

            // Both of them have been off for a while.
            foreach (var arm in new[] { kept, left })
            {
                SEntMan.EnsureComponent<WolfmedNecrosisComponent>(arm).DetachedAt = Now() - TimeSpan.FromSeconds(60);
            }

            Assert.That(Cast(psion, kept));
            Assert.That(psion.Comp.Holds, Is.EqualTo(1));
            Assert.That(Cast(psion, body), Is.False, "it kept somebody who was still using it.");
            Assert.That(psion.Comp.Holds, Is.EqualTo(1), "a refused Keep cost Focus.");
        });

        await RunSeconds(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Off(left), Is.EqualTo(80f).Within(2f));
            Assert.That(Off(kept), Is.EqualTo(60f).Within(6f), "the arm went on going off.");
            SEntMan.GetComponent<WGPsionicKeptComponent>(kept).Until = TimeSpan.Zero;
        });

        await RunSeconds(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGPsionicKeptComponent>(kept), Is.False, "it never ended.");
            Assert.That(Off(kept), Is.GreaterThan(70f), "the clock never started again.");

            var gone = SEntMan.GetComponent<WolfmedNecrosisComponent>(left);
            gone.DetachedAt = Now() - TimeSpan.FromHours(2);
            Assert.That(SEntMan.System<WolfmedNecrosisSystem>().GetSeveredState((left, gone)), Is.EqualTo(WolfmedSeveredLimbState.Necrotic));
            Assert.That(Cast(Psion(map), left), Is.False, "it kept something past saving.");
        });
    }

    [Test]
    public async Task KeepStopsABodyRotting()
    {
        var map = await CreateTestMap();
        EntityUid kept = default, left = default;

        await Server.WaitAssertion(() =>
        {
            kept = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            left = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            foreach (var body in new[] { kept, left })
            {
                SEntMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
            }

            Assert.That(Cast(Psion(map), kept));
        });

        var before = TimeSpan.Zero;
        await Server.WaitPost(() => before = SEntMan.GetComponent<PerishableComponent>(kept).RotAccumulator);
        await RunSeconds(15);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<PerishableComponent>(left).RotAccumulator, Is.GreaterThan(before), "nothing rots here at all.");
            Assert.That(SEntMan.GetComponent<PerishableComponent>(kept).RotAccumulator, Is.EqualTo(before), "it went on going off.");
        });
    }

    private Entity<WGPsionComponent> Psion(TestMapData map)
    {
        var psionics = SEntMan.System<WGPsionicsSystem>();
        var psion = psionics.MakePsion(SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords), 1, "WGPsionicStasis")!.Value;
        psionics.SetHolds(psion, 2);
        return psion;
    }

    private bool Cast(Entity<WGPsionComponent> psion, EntityUid target) =>
        SEntMan.System<WGPsionicsSystem>().TryCast(psion, "WGPsionicKeep", target, null);

    private EntityUid Part(EntityUid body, BodyPartType type, BodyPartSymmetry side) =>
        SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, type, symmetry: side).First().Id;

    private TimeSpan Now() => Server.ResolveDependency<IGameTiming>().CurTime;

    private float Off(EntityUid part) => (float) (Now() - SEntMan.GetComponent<WolfmedNecrosisComponent>(part).DetachedAt!.Value).TotalSeconds;
}
