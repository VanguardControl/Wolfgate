#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._WG.Noise;
using Content.Client._WG.Psionics.Strain;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Stasis;
using Content.Server._WG.Psionics.Strain;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Stasis;
using Content.Shared._WG.Psionics.Strain;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Traits.Assorted;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>What an Esper who has pushed too hard can't hide, and the two things they can still do for somebody else.</summary>
[TestFixture]
public sealed class WGPsionicStrainTest
{
    private const string Hush = "WGPsionicHush";
    private const string Stasis = "WGPsionicStasis";

    [Test]
    public async Task TheirBurnShowsAndTheirEarsRing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var psionics = server.System<WGPsionicsSystem>();
        var examine = server.System<ExamineSystemShared>();
        var overlay = client.System<WGPsionicBleedSystem>().Overlay;
        var mob = await Embody(pair);
        var second = (int) server.Timing.TickRate;
        WGPsionComponent psion = default!;

        await server.WaitPost(() =>
        {
            psion = psionics.MakePsion(mob, 4, Hush)!.Value.Comp;
            psion.Colour = Color.FromHex("#33CC66");
            psionics.Burn((mob, psion), 1);
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            var bleed = server.EntMan.GetComponent<WGPsionicBleedComponent>(mob);
            Assert.That((bleed.Grade, bleed.Colour, bleed.Ash), Is.EqualTo((1, psion.Colour, false)));
            Assert.That(examine.GetExamineText(mob, mob).ToMarkup(), Does.Contain("veins"));
        });

        var theirs = client.EntMan.GetEntity(server.EntMan.GetNetEntity(mob));
        await client.WaitAssertion(() =>
        {
            Assert.That(overlay.Grade, Is.EqualTo(1), "they couldn't see their own burn.");
            var sprites = client.System<SpriteSystem>();
            var sprite = client.EntMan.GetComponent<SpriteComponent>(theirs);
            Assert.That(sprites.LayerMapTryGet((theirs, sprite), WGPsionicBleedSystem.Layer, out var index, false));
            Assert.That(sprite[index].Visible, "their own temples didn't show it.");
            Assert.That(sprites.LayerMapTryGet((theirs, sprite), "head", out var hat, false) && hat > index, "it was drawn over their hat.");
        });

        await server.WaitPost(() => psionics.BurnOut((mob, psion)));
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() => Assert.That(server.EntMan.GetComponent<WGPsionicBleedComponent>(mob).Ash));
        await client.WaitAssertion(() => Assert.That(overlay.Grade, Is.EqualTo(3)));

        await server.WaitPost(() =>
        {
            psion.BurnoutRemaining = 0f;
            psion.Strain = 0;
            server.EntMan.Dirty(mob, psion);
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() => Assert.That(server.EntMan.HasComponent<WGPsionicBleedComponent>(mob), Is.False));
        await client.WaitAssertion(() =>
        {
            var sprites = client.System<SpriteSystem>();
            Assert.That(sprites.LayerMapTryGet((theirs, client.EntMan.GetComponent<SpriteComponent>(theirs)), WGPsionicBleedSystem.Layer, out _, false), Is.False);
            Assert.That(overlay.Grade, Is.Zero);
        });

        // Ringing ears are theirs alone, and theirs to turn off.
        var gain = client.System<WGMasterGainSystem>();
        await client.WaitAssertion(() => Assert.That(gain.Factor(), Is.EqualTo(1f)));
        await server.WaitPost(() => server.System<WGPsionicStrainSystem>().Ring(mob, 75f));
        await pair.RunTicksSync(second * 3);
        await client.WaitAssertion(() => Assert.That(gain.Factor(), Is.EqualTo(0.5f).Within(0.01f), "the world was as loud as ever."));
        await client.WaitPost(() => client.CfgMan.SetCVar(WGPsionicsCVars.RingingEars, false));
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() => Assert.That(gain.Factor(), Is.EqualTo(1f), "it couldn't be turned off."));

        // The cracks keep their shape in any window.
        Assert.That(WGPsionicBleedOverlay.Fill(new Vector2i(640, 360), new Vector2i(1280, 720)), Is.EqualTo(new UIBox2(0, 0, 640, 360)));
        Assert.That(WGPsionicBleedOverlay.Fill(new Vector2i(640, 360), new Vector2i(720, 720)), Is.EqualTo(new UIBox2(140, 0, 500, 360)));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NoiseShakesTheirHandsAndQuietSettlesThem()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var psionics = server.System<WGPsionicsSystem>();
        var strain = server.System<WGPsionicStrainSystem>();
        var hands = server.System<SharedHandsSystem>();
        EntityUid mob = default, tool = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            server.CfgMan.SetCVar(WGPsionicsCVars.TremorSlip, 1f);
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            tool = entMan.SpawnAttachedTo("Wrench", map.GridCoords);
            var psion = psionics.MakePsion(mob, 6, Stasis)!.Value.Comp;
            var ent = (mob, psion);
            Assert.That(hands.TryPickupAnyHand(mob, tool));

            psion.Quiet = WGPsionicQuiet.Quiet;
            psionics.SetHolds(ent, 6);
            Assert.That(psionics.TryCast(ent, "WGPsionicCatch", null, null));
            Assert.That(entMan.HasComponent<WGPsionicTremorComponent>(mob), Is.False, "a quiet power shook them.");

            psion.Quiet = WGPsionicQuiet.Loud;
            Assert.That(psionics.TryCast(ent, "WGPsionicCatch", null, null));
            Assert.That(entMan.HasComponent<WGPsionicTremorComponent>(mob), "noise didn't.");
            Assert.That(hands.IsHolding(mob, tool), "the power that started it already cost them their tool.");

            Assert.That(psionics.TryCast(ent, "WGPsionicCatch", null, null));
            Assert.That(hands.IsHolding(mob, tool), Is.False, "nothing slipped.");
            Assert.That(hands.TryPickupAnyHand(mob, tool));
            Assert.That(psionics.TryCast(ent, "WGPsionicCatch", null, null));
            Assert.That(hands.IsHolding(mob, tool), "it slipped twice in a row.");

            // It can only be built up so far.
            strain.Shake(mob, 9999f);
            var left = entMan.GetComponent<WGPsionicTremorComponent>(mob).Until - server.Timing.CurTime;
            Assert.That(left.TotalSeconds, Is.EqualTo(180).Within(1));

            // Six times sooner at rest.
            entMan.GetComponent<WGPsionicTremorComponent>(mob).Until = server.Timing.CurTime + System.TimeSpan.FromSeconds(12);
            Assert.That(psionics.BeginStill(ent));
        });

        await pair.RunTicksSync((int) server.Timing.TickRate * 4);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGPsionicTremorComponent>(mob), Is.False, "resting didn't settle them."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyAGreatPowerLeavesTheirEarsRinging()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var psionics = server.System<WGPsionicsSystem>();
        await server.WaitAssertion(() =>
        {
            var mob = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var psion = psionics.MakePsion(mob, 6, Stasis)!.Value.Comp;
            psionics.SetHolds((mob, psion), 6);
            Assert.That(psionics.TryCast((mob, psion), "WGPsionicCatch", null, null));
            Assert.That(server.EntMan.HasComponent<WGPsionicRingingComponent>(mob), Is.False);
            psionics.SetHolds((mob, psion), 6);
            Assert.That(psionics.TryCast((mob, psion), "WGPsionicStop", null, null));
            Assert.That(server.EntMan.HasComponent<WGPsionicRingingComponent>(mob));
        });

        // Half the world is gone in a second and a half, and it is some time coming back.
        Assert.That(WGPsionicRingingSystem.Left(0f, 60f), Is.EqualTo(1f));
        Assert.That(WGPsionicRingingSystem.Left(10f, 60f), Is.EqualTo(0.5f));
        Assert.That(WGPsionicRingingSystem.Left(48f, 60f), Is.EqualTo(0.75f).Within(0.01f));
        Assert.That(WGPsionicRingingSystem.Left(60f, 60f), Is.EqualTo(1f));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ABracedBarrierTakesOneMoreHitAndTheyPayForIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var psionics = server.System<WGPsionicsSystem>();
        var stasis = server.System<WGPsionicStasisSystem>();

        await server.WaitAssertion(() =>
        {
            var mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var psion = psionics.MakePsion(mob, 6, Stasis)!.Value.Comp;
            var ent = (mob, psion);
            var here = server.System<SharedTransformSystem>().GetMapCoordinates(mob);
            Assert.That(psionics.TryCast(ent, "WGPsionicNotYet", null, null), Is.False, "there was no Barrier to hold.");

            // A Barrier they never braced costs them nothing.
            psionics.SetHolds(ent, 6);
            Assert.That(psionics.TryCast(ent, "WGPsionicBarrier", null, null));
            stasis.Soak((mob, entMan.GetComponent<WGPsionicBarrierComponent>(mob)), 500f, here);
            Assert.That(entMan.HasComponent<WGPsionicBarrierComponent>(mob), Is.False);
            Assert.That(psion.Strain, Is.Zero);

            Raise();
            stasis.Soak((mob, entMan.GetComponent<WGPsionicBarrierComponent>(mob)), 500f, here);
            Assert.That(entMan.GetComponent<WGPsionicBarrierComponent>(mob).PastLimit, "it broke anyway.");
            Assert.That(psion.Strain, Is.EqualTo(3), "it came free.");
            stasis.Soak((mob, entMan.GetComponent<WGPsionicBarrierComponent>(mob)), 5f, here);
            Assert.That(entMan.HasComponent<WGPsionicBarrierComponent>(mob), Is.False, "it held for more than one.");
            Assert.That(psion.BurnoutRemaining, Is.Zero);

            // Already burnt as badly as anybody can be: the same again burns them out.
            Raise();
            stasis.Soak((mob, entMan.GetComponent<WGPsionicBarrierComponent>(mob)), 500f, here);
            Assert.That(psion.BurnoutRemaining, Is.GreaterThan(300f));
            return;

            void Raise()
            {
                psionics.SetHolds(ent, 6);
                Assert.That(psionics.TryCast(ent, "WGPsionicBarrier", null, null));
                Assert.That(psionics.TryCast(ent, "WGPsionicNotYet", null, null));
                Assert.That(psionics.TryCast(ent, "WGPsionicNotYet", null, null), Is.False, "it could be braced twice.");
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ABurnoutHasOneRollAndOneRescue()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var chances = server.System<WGPsionicLastChanceSystem>();
        var states = server.System<MobStateSystem>();
        var friend = await Embody(pair);

        await server.WaitAssertion(() =>
        {
            var at = entMan.GetComponent<TransformComponent>(friend).Coordinates;
            var esper = entMan.SpawnAttachedTo("MobHuman", at);
            var psion = psionics.MakePsion(esper, 6, Stasis)!.Value.Comp;
            var ent = (esper, psion);
            server.CfgMan.SetCVar(WGPsionicsCVars.LastChance, 1f);

            Fall();
            Assert.That(entMan.HasComponent<WGPsionicLastChanceComponent>(esper), Is.False, "somebody who can still draw was given a last chance.");

            psionics.BurnOut(ent);
            Fall();
            var chance = entMan.GetComponent<WGPsionicLastChanceComponent>(esper);
            Assert.That((chance.Kind, chance.Target), Is.EqualTo((WGPsionicLastChance.Shield, (EntityUid?) friend)));
            Assert.That(chance.Action, Is.Not.Null, "there was no button.");
            psion.BurnoutRemaining = 40f;
            Assert.That(chances.Take((esper, chance)));
            Assert.That(entMan.HasComponent<WGPsionicBarrierComponent>(friend), "nothing covered them.");
            Assert.That(psion.BurnoutRemaining, Is.GreaterThan(300f), "it didn't start their burnout again.");
            Assert.That(chance.Action, Is.Null);

            Fall();
            Assert.That(chance.Kind, Is.EqualTo(WGPsionicLastChance.None), "the same burnout gave them another.");

            // A roll that comes to nothing is still the roll.
            entMan.RemoveComponent<WGPsionicLastChanceComponent>(esper);
            server.CfgMan.SetCVar(WGPsionicsCVars.LastChance, 0f);
            Fall();
            server.CfgMan.SetCVar(WGPsionicsCVars.LastChance, 1f);
            Fall();
            Assert.That(entMan.GetComponent<WGPsionicLastChanceComponent>(esper).Kind, Is.EqualTo(WGPsionicLastChance.None), "it was rolled again.");
            return;

            void Fall()
            {
                states.ChangeMobState(friend, MobState.Alive);
                states.ChangeMobState(friend, MobState.Critical);
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ALifeForALife()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var trades = server.System<WGPsionicLifeTradeSystem>();
        var states = server.System<MobStateSystem>();
        var minds = server.System<SharedMindSystem>();
        var friend = await Embody(pair);
        EntityUid esper = default;
        WGPsionComponent psion = default!;

        await server.WaitAssertion(() =>
        {
            esper = entMan.SpawnAttachedTo("MobHuman", entMan.GetComponent<TransformComponent>(friend).Coordinates);
            psion = psionics.MakePsion(esper, 2, Hush)!.Value.Comp;
            Assert.That(trades.Begin((esper, psion), friend), Is.False, "somebody just starting out could.");
            psionics.MakePsion(esper, 6);
            Assert.That(trades.Begin((esper, psion), friend), Is.False, "they offered it to somebody living.");
            server.System<WolfmedLifeSystem>().Kill(friend);
            Assert.That(states.IsDead(friend));
            psionics.BurnOut((esper, psion));
            Assert.That(trades.Begin((esper, psion), friend), Is.False, "they were burnt out.");
            psion.BurnoutRemaining = 0f;
            Assert.That(trades.Begin((esper, psion), friend));
            Assert.That(trades.Offering(esper));
        });

        // Somebody else gets there first, and nobody loses anything.
        await server.WaitPost(() => states.ChangeMobState(friend, MobState.Alive));
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(trades.Offering(esper), Is.False);
            Assert.That(states.IsAlive(esper));
            server.System<WolfmedLifeSystem>().Kill(friend);
            Assert.That(trades.Trade((esper, psion), friend));
            Assert.That(states.IsAlive(friend), "they didn't wake.");
            Assert.That(states.IsDead(esper), "it cost nothing.");
            Assert.That(entMan.HasComponent<UnrevivableComponent>(esper), "a shock would undo it.");
            Assert.That(minds.TryGetMind(friend, out _, out var mind) && mind.CurrentEntity == friend, "they woke with nobody in them.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Gives the test's player a human body, as their own character is of a species picked at random.</summary>
    private static async Task<EntityUid> Embody(TestPair pair)
    {
        var map = await pair.CreateTestMap();
        EntityUid mob = default;
        await pair.Server.WaitPost(() =>
        {
            pair.Server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = pair.Server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            pair.Server.System<SharedMindSystem>().ControlMob(pair.Player!.UserId, mob);
        });
        await pair.RunTicksSync(20);
        return mob;
    }
}
