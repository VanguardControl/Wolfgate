using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Echo;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Stunnable;
using System.Linq;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Echo: Read sees minds near and the marked one far, Unobserved needs nobody watching, Dread needs consent, Summon calls one leashed Angler.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicReadSystem))]
public sealed class WGPsionicEchoTest
{
    private const string Echo = "WGPsionicEcho";

    private static async Task<(Content.IntegrationTests.Pair.TestPair Pair, TestMapData Map)> Start(int length)
    {
        var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        await pair.Server.WaitPost(() =>
        {
            pair.Server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var maps = pair.Server.System<SharedMapSystem>();
            for (var x = 0; x < length; x++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
        });
        return (pair, map);
    }

    /// <summary>Read says when somebody goes into harm mode, who they then strike at, and what they last heard.</summary>
    [Test]
    public async Task ReadFeelsWhatSomebodyMeansToDo()
    {
        var (pair, map) = await Start(1);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var read = server.System<WGPsionicReadSystem>();
        var combat = server.System<SharedCombatModeSystem>();
        EntityUid mob = default, target = default, victim = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(200f, 260f), map.MapId));
            target = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(204f, 260f), map.MapId));
            victim = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(205f, 260f), map.MapId));
            var psionics = server.System<WGPsionicsSystem>();
            var ent = psionics.MakePsion(mob, 2, Echo).Value;
            psionics.SetHolds(ent, 3);

            Assert.That(read.Scraps(mob, target), Has.Count.EqualTo(1), "there was nothing to remember.");
            var chat = server.System<ChatSystem>();
            chat.TrySendInGameICMessage(victim, "the crate goes out through the back door tonight", InGameICChatType.Speak, ChatTransmitRange.Normal);
            chat.TrySendInGameICMessage(target, "nobody tells the captain", InGameICChatType.Speak, ChatTransmitRange.Normal);
            var scraps = read.Scraps(mob, target);
            Assert.That(scraps, Has.Count.EqualTo(2));
            Assert.That(scraps[0], Does.StartWith("They heard"));
            Assert.That(scraps[1], Does.StartWith("They said"));

            Assert.That(psionics.TryCast(ent, "WGPsionicRead", target, null));
            Assert.That(Marked().Harm, Is.False, "somebody standing about means harm.");
            combat.SetInCombatMode(target, true);
            Assert.That(Marked().Harm, "they mean harm and it doesn't show.");
            Assert.That(Marked().Meant, Is.EqualTo(Marked().Position), "it knew who before anybody could.");

            Assert.That(server.System<ActionBlockerSystem>().CanAttack(target, victim));
            Assert.That(read.Means(target), Is.EqualTo(victim));
            Assert.That(Marked().Meant.X, Is.EqualTo(205f).Within(0.1f));
            combat.SetInCombatMode(target, false);
            Assert.That(Marked().Harm, Is.False, "they calmed down and it didn't show.");
            entMan.RemoveComponent<WGPsionicReadMarkComponent>(mob);
            Assert.That(entMan.HasComponent<WGPsionicReadUponComponent>(target), Is.False);
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(target);
            entMan.DeleteEntity(victim);
        });

        await pair.CleanReturnAsync();
        return;

        WGPsionicMindLight Marked() => read.Minds(mob).Single(light => light.Marked);
    }

    [Test]
    public async Task ReadSeesMindsNearAndTheMarkedOneFar()
    {
        var (pair, map) = await Start(1);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var read = server.System<WGPsionicReadSystem>();

        await server.WaitAssertion(() =>
        {
            var mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(200f, 200f), map.MapId));
            var near = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(204f, 200f), map.MapId));
            var far = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(225f, 200f), map.MapId));
            Assert.That(read.Minds(mob), Is.Empty, "someone without Read reads minds.");

            var ent = psionics.MakePsion(mob, 6, Echo).Value;
            var minds = read.Minds(mob);
            Assert.That(minds, Has.Count.EqualTo(1), "Read should see the near mind and not the far one.");
            Assert.That(minds[0].State, Is.EqualTo(WGPsionicMindState.Calm));
            Assert.That(minds[0].Position.X, Is.EqualTo(204f).Within(0.1f));

            server.System<SharedStunSystem>().TryStun(near, System.TimeSpan.FromSeconds(3), true);
            Assert.That(read.Minds(mob)[0].State, Is.EqualTo(WGPsionicMindState.Afraid), "a stunned mind should read as afraid.");

            psionics.SetHolds(ent, 1);
            Assert.That(psionics.TryCast(ent, "WGPsionicRead", far, null), "Read couldn't mark someone in sight.");
            Assert.That(ent.Comp.Holds, Is.Zero);
            minds = read.Minds(mob);
            Assert.That(minds, Has.Count.EqualTo(2), "the marked mind isn't seen past the range.");
            Assert.That(minds.Exists(m => m.Marked && Math.Abs(m.Position.X - 225f) < 0.1f));

            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(near);
            entMan.DeleteEntity(far);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A light over the Esper's own body would be in the way of touching themselves with their eyes shut.</summary>
    [Test]
    public async Task AnIpcReadsAsOneMindAndNotToItself()
    {
        var (pair, map) = await Start(1);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var mob = entMan.Spawn("MobIPC", new MapCoordinates(new Vector2(200f, 200f), map.MapId));
            var other = entMan.Spawn("MobIPC", new MapCoordinates(new Vector2(204f, 200f), map.MapId));
            // Only an Organic IPC can be an Esper. The other one is a machine, and still a mind to read.
            server.System<SharedHumanoidAppearanceSystem>()
                .LoadProfile(mob, HumanoidCharacterProfile.DefaultWithSpecies("IPC").WithBiotype(WGBiotype.Organic));
            Assert.That(server.System<WGPsionicsSystem>().MakePsion(mob, 6, Echo), Is.Not.Null);
            var minds = server.System<WGPsionicReadSystem>().Minds(mob);
            Assert.That(minds, Has.Count.EqualTo(1), "a brain was read apart from the body it sits in.");
            Assert.That(minds[0].Position.X, Is.EqualTo(204f).Within(0.1f));

            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(other);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UnobservedNeedsNobodyWatching()
    {
        var (pair, map) = await Start(12);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var unobserved = server.System<WGPsionicUnobservedSystem>();
        var transforms = server.System<SharedTransformSystem>();
        var grid = map.Grid.Owner;

        await server.WaitAssertion(() =>
        {
            unobserved.ObserversNeedPlayers = false;
            try
            {
                // A wall above the corridor, between the psion and where the second observer stands.
                server.System<SharedMapSystem>().SetTile(grid, map.Grid.Comp, new Vector2i(3, 1), map.Tile.Tile);
                entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, new Vector2(3.5f, 1.5f)));

                var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(1.5f, 0.5f)));
                var observer = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(4.5f, 0.5f)));
                var ent = psionics.MakePsion(mob, 6, Echo).Value;
                psionics.SetHolds(ent, 3);
                var spot = new EntityCoordinates(grid, new Vector2(8.5f, 0.5f));

                Assert.That(psionics.TryCast(ent, "WGPsionicUnobserved", null, spot), Is.False, "Unobserved worked in plain sight.");
                Assert.That(ent.Comp.Holds, Is.EqualTo(3), "a refused Unobserved cost Holds.");

                // Now it sees the spot but not the psion.
                transforms.SetCoordinates(observer, new EntityCoordinates(grid, new Vector2(8.5f, 3.5f)));
                Assert.That(psionics.TryCast(ent, "WGPsionicUnobserved", null, spot), Is.False, "Unobserved landed on a watched spot.");

                entMan.DeleteEntity(observer);
                Assert.That(psionics.TryCast(ent, "WGPsionicUnobserved", null, spot), "Unobserved was refused with nobody watching.");
                Assert.That(entMan.GetComponent<TransformComponent>(mob).LocalPosition.X, Is.EqualTo(8.5f).Within(0.01f));
                Assert.That(ent.Comp.Holds, Is.EqualTo(2));

                Assert.That(psionics.TryCast(ent, "WGPsionicUnobserved", null, new EntityCoordinates(grid, new Vector2(8.5f, 4.5f))),
                    Is.False, "Unobserved crossed open space.");
                entMan.DeleteEntity(mob);
            }
            finally
            {
                unobserved.ObserversNeedPlayers = true;
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DreadNeedsTheHorrorToggle()
    {
        var (pair, map) = await Start(6);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var grid = map.Grid.Owner;

        await server.WaitAssertion(() =>
        {
            var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(1.5f, 0.5f)));
            var victim = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(3.5f, 0.5f)));
            var consent = entMan.EnsureComponent<ConsentComponent>(victim);
            consent.ConsentSettings.Toggles["WGPsionicHorror"] = "off";
            var ent = psionics.MakePsion(mob, 6, Echo).Value;
            psionics.SetHolds(ent, 6);

            Assert.That(psionics.TryCast(ent, "WGPsionicDread", victim, null), Is.False, "Dread reached someone who opted out.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(6), "a Dread that found nothing cost Holds.");
            Assert.That(entMan.HasComponent<WGPsionicDreadComponent>(victim), Is.False);

            consent.ConsentSettings.Toggles["WGPsionicHorror"] = "on";
            Assert.That(psionics.TryCast(ent, "WGPsionicDread", victim, null), "Dread was refused.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(3));
            var dread = entMan.GetComponent<WGPsionicDreadComponent>(victim);
            Assert.That((dread.Until - server.Timing.CurTime).TotalSeconds, Is.EqualTo(20).Within(0.5));
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 21f));
        await server.WaitAssertion(() =>
        {
            var query = entMan.EntityQueryEnumerator<WGPsionicDreadComponent>();
            Assert.That(query.MoveNext(out var left, out var leftDread), Is.False, "Dread outlasted its twenty seconds.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SummonCallsOneLeashedAnglerThatEnds()
    {
        var (pair, map) = await Start(8);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var anglers = server.System<WGPsionicAnglerSystem>();
        var transforms = server.System<SharedTransformSystem>();
        var grid = map.Grid.Owner;
        EntityUid mob = default, angler = default;

        await server.WaitAssertion(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(1.5f, 0.5f)));
            var ent = psionics.MakePsion(mob, 6, Echo).Value;
            psionics.SetHolds(ent, 6);
            Assert.That(psionics.TryCast(ent, "WGPsionicSummon", null, new EntityCoordinates(grid, new Vector2(3.5f, 0.5f))),
                "Summon was refused.");
            Assert.That(anglers.AnglerOf(mob), Is.Not.Null, "no Angler came.");
            angler = anglers.AnglerOf(mob)!.Value;
            Assert.That(server.System<WGPsionicReadSystem>().Minds(mob), Is.Empty, "the light of a mind covered the Angler.");

            psionics.SetHolds(ent, 6);
            Assert.That(psionics.TryCast(ent, "WGPsionicSummon", null, new EntityCoordinates(grid, new Vector2(4.5f, 0.5f))),
                Is.False, "a second Angler was called.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(6));

            transforms.SetCoordinates(mob, new EntityCoordinates(map.MapUid, new Vector2(60f, 0.5f)));
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 1f));
        await server.WaitAssertion(() =>
        {
            var at = transforms.GetMapCoordinates(angler).Position;
            Assert.That((at - transforms.GetMapCoordinates(mob).Position).Length(), Is.LessThan(2f), "the Angler slipped its leash.");
            entMan.GetComponent<WGPsionicAnglerComponent>(angler).Until = server.Timing.CurTime;
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 1f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(angler), "the Angler outlasted its time.");
            entMan.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }
}
