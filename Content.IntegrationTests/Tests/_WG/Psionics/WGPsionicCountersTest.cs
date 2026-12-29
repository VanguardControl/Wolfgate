using System.Numerics;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Counters;
using Content.Server.Cuffs;
using Content.Shared._WG.Psionics.Counters;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>What everyone else has against psions: each counter dampens or dulls, and lets go when it should.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicCountersSystem))]
public sealed class WGPsionicCountersTest
{
    private const string Hush = "WGPsionicHush";

    [Test]
    public async Task TheNoiseGrenadeDampensAndForcesTheSunkUp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var counters = server.System<WGPsionicCountersSystem>();
        var mob = EntityUid.Invalid;
        var sunk = EntityUid.Invalid;
        var far = EntityUid.Invalid;
        var grenade = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(200f, 200f), map.MapId));
            sunk = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(203f, 200f), map.MapId));
            far = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(220f, 200f), map.MapId));
            grenade = entMan.Spawn("WGPsionicNoiseGrenade", new MapCoordinates(new Vector2(201f, 200f), map.MapId));
            psionics.MakePsion(mob, 1, Hush);
            psionics.MakePsion(far, 1, Hush);
            entMan.AddComponent<WGPsionicSunkComponent>(sunk);
            Assert.That(psionics.Listen(mob).Dampened, Is.False, "an unprimed grenade already dampens.");

            counters.Scream((grenade, entMan.GetComponent<WGPsionicNoiseGrenadeComponent>(grenade)));
            Assert.That(psionics.Listen(mob).Dampened, "a screaming grenade doesn't dampen a psion beside it.");
            Assert.That(psionics.Listen(far).Dampened, Is.False, "the grenade reaches past six tiles.");
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            var forced = entMan.GetComponent<WGPsionicNoiseGrenadeComponent>(grenade).Forced;
            Assert.That(forced, Is.EquivalentTo(new[] { sunk }), "the grenade didn't force up exactly the sunk.");
            Assert.That(entMan.HasComponent<StunnedComponent>(sunk), "the one forced up wasn't stunned.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 21f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(grenade), "the grenade outlived its twenty seconds.");
            Assert.That(psionics.Listen(mob).Dampened, Is.False);
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(sunk);
            entMan.DeleteEntity(far);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DampingCuffsStopDrawingAndPowers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var counters = server.System<WGPsionicCountersSystem>();
        var cuffable = server.System<CuffableSystem>();
        var mob = EntityUid.Invalid;
        var victim = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            victim = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var ent = psionics.MakePsion(mob, 1, Hush).Value;
            psionics.SetHolds(ent, 1);
            var cuffs = entMan.SpawnAttachedTo("WGPsionicDampingCuffs", map.GridCoords);
            Assert.That(cuffable.TryAddNewCuffs(mob, mob, cuffs));
            Assert.That(counters.IsDampingRestrained(mob));
            Assert.That(psionics.Listen(mob).Dampened, "damping cuffs don't dampen.");
            Assert.That(psionics.TryCast(ent, "WGPsionicHush", victim, null), Is.False, "a psion in damping cuffs used a power.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(1));
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(victim);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheWhiteNoiseGeneratorKeepsItsGridLoudWhileOn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var receivers = server.System<SharedPowerReceiverSystem>();
        var mob = EntityUid.Invalid;
        var generator = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            // A second tile, so the psion stands clear of the machine and stays aboard.
            server.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
            psionics.MakePsion(mob, 1, Hush);
            generator = entMan.SpawnAttachedTo("WGPsionicWhiteNoiseGenerator", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            server.System<SharedTransformSystem>().AnchorEntity(generator);
            Assert.That(psionics.GridIsLoud(map.Grid), Is.False, "an unpowered generator keeps the grid loud.");
            receivers.SetNeedsPower(generator, false);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(psionics.GridIsLoud(map.Grid), "a running generator doesn't keep its grid loud.");
            Assert.That(psionics.Listen(mob).Dampened, "a psion on a loud grid isn't dampened.");
            receivers.SetPowerDisabled(generator, true);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(psionics.GridIsLoud(map.Grid), Is.False, "a generator switched off keeps the grid loud.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(generator);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheDullingDrugStopsTheDrawButKeepsTheHolds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var mob = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-200f, 200f), map.MapId));
            var ent = psionics.MakePsion(mob, 2, Hush).Value;
            psionics.SetHolds(ent, 2);
            var ev = new WGPsionicDullEvent(mob, System.TimeSpan.FromSeconds(3));
            entMan.EventBus.RaiseLocalEvent(mob, ref ev, true);
            Assert.That(entMan.HasComponent<WGPsionicDulledComponent>(mob), "the drug didn't dull the psion.");
            Assert.That(psionics.Listen(mob).Multiplier, Is.Zero, "a dulled psion can still draw.");
            Assert.That(psionics.Listen(mob).Dampened, Is.False, "the drug strips Holds as a dampener would.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(2));
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 4f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicDulledComponent>(mob), Is.False, "the drug never wore off.");
            Assert.That(psionics.Listen(mob).Multiplier, Is.GreaterThan(0f));
            entMan.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }
}
