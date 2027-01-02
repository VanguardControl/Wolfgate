#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.NpcNav;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Numob;
using Content.Server.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.NpcSquads;

/// <summary>Squads on a planet and a ship standing in their way: they stand beside her and not under her, and get off her again.</summary>
[TestFixture]
[TestOf(typeof(WGSquadSystem))]
public sealed class SquadShipTest
{
    private static readonly Vector2i Size = new(24, 14);

    private static IEnumerable<TestCaseData> Ships()
    {
        yield return new TestCaseData(Size, 0d, null).SetName("{m}(Straight)");
        yield return new TestCaseData(Size, 33d, null).SetName("{m}(Turned)");
        yield return new TestCaseData(new Vector2i(36, 30), 20d, (Func<int, int, bool>) ((x, y) => x < 11 || y < 9 || y > 20)).SetName("{m}(Horseshoe)");
        yield return new TestCaseData(new Vector2i(34, 34), 10d, (Func<int, int, bool>) ((x, y) => x is < 11 or > 22 || y is < 11 or > 22)).SetName("{m}(Yard)");
    }

    /// <summary>A place under a ship is moved out beside her, to the side somebody comes from or else her nearest.</summary>
    [Test]
    [TestCaseSource(nameof(Ships))]
    public async Task APlaceUnderAShipIsMovedBesideHer(Vector2i size, double degrees, Func<int, int, bool>? shape)
    {
        await using var pair = await PoolManager.GetServerClient();
        var (ground, id) = await GroundTestKit.Ground(pair);
        var ship = await GroundTestKit.Land(pair, id, Vector2.Zero, degrees, size, shape);
        await pair.Server.WaitAssertion(() =>
        {
            var squads = pair.Server.System<WGSquadSystem>();
            var transform = pair.Server.System<SharedTransformSystem>();
            foreach (var deck in new[] { new Vector2(4.5f, size.Y / 2f), new Vector2(size.X / 2f, 4.5f), new Vector2(5.5f, 5.5f) })
            {
                var under = Vector2.Transform(deck, transform.GetWorldMatrix(ship));
                for (var turn = 0; turn < 12; turn++)
                {
                    var from = Angle.FromDegrees(turn * 30 + 7).ToVec() * 45f;
                    var at = transform.ToWorldPosition(squads.Footing(ground, under, from));
                    Assert.That(GroundTestKit.Off(pair, ship, at), Is.InRange(0.5f, 5f), $"{deck} from {from} is moved to {at}.");
                    Assert.That(Enumerable.Range(0, 200).Any(step => squads.IsUnderShip(ground, Vector2.Lerp(at, from, step / 200f))), Is.False,
                        $"{at} isn't on the side of {from}.");
                }

                var near = transform.ToWorldPosition(squads.Footing(ground, under));
                Assert.That(GroundTestKit.Off(pair, ship, near), Is.InRange(0.5f, 5f), $"{deck} is moved to {near}.");
                Assert.That((near - under).Length(), Is.LessThan(12f), "That isn't her nearest side.");
            }

            var clear = new Vector2(-30.5f, 3.5f);
            Assert.That(transform.ToWorldPosition(squads.Footing(ground, clear, Vector2.Zero)), Is.EqualTo(clear), "A clear place was moved.");
        });

        await pair.Server.WaitPost(() => pair.Server.EntMan.DeleteEntity(ground));
        await pair.CleanReturnAsync();
    }

    /// <summary>A squad sent to a place under a ship stands beside her, and one sent past her walks round her.</summary>
    [Test]
    public async Task ASquadGoesBesideHerAndRoundHer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var (ground, id) = await GroundTestKit.Ground(pair);
        var ship = await GroundTestKit.Land(pair, id, Vector2.Zero, 25, Size);
        await NumobTestKit.StayAwake(pair, async () =>
        {
            var (squad, men) = await Muster(pair, ground, new Vector2(-26.5f, -2.5f));
            foreach (var (to, side) in new[] { (Vector2.Zero, -1), (new Vector2(26.5f, 3.5f), 1), (Vector2.Zero, 1) })
            {
                await server.WaitPost(() => server.System<WGSquadSystem>().Command(squad, WGSquadOrder.Move, new EntityCoordinates(ground, to),
                    new List<EntityCoordinates>(), together: true));
                await Until(pair, () => squad.Comp.Arrived, $"They never got to {to}.", () => Assert.That(OnHer(pair, ship, men), Is.Empty, $"They walk over her on the way to {to}."));
                await server.WaitAssertion(() =>
                {
                    foreach (var man in men)
                    {
                        var at = At(pair, man);
                        Assert.That(GroundTestKit.Off(pair, ship, at), Is.InRange(0.3f, to == Vector2.Zero ? 8f : 30f), $"One of them stands at {at}.");
                        Assert.That(MathF.Sign(at.X), Is.EqualTo(side), $"One of them stands at {at}, on the other side of her.");
                    }
                });
            }
        });

        await server.WaitPost(() => server.EntMan.DeleteEntity(ground));
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever holds a place a ship comes down on gets off her, has a post beside her and stays off her. Once she is gone the old post is theirs again.</summary>
    [Test]
    public async Task WhoeverSheComesDownOnGetsOffHer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var (ground, id) = await GroundTestKit.Ground(pair);
        await NumobTestKit.StayAwake(pair, async () =>
        {
            var (squad, men) = await Muster(pair, ground, new Vector2(1.5f, -2.5f));
            var posts = new List<EntityCoordinates>();
            await server.WaitPost(() =>
            {
                posts = men.Select(man => server.EntMan.GetComponent<TransformComponent>(man).Coordinates).ToList();
                server.System<WGSquadSystem>().Command(squad, WGSquadOrder.Hold, posts: posts.ToList());
            });
            await pair.RunSeconds(1f);

            var ship = await GroundTestKit.Land(pair, id, Vector2.Zero, 25, Size);
            await server.WaitAssertion(() =>
            {
                var transform = server.System<SharedTransformSystem>();
                foreach (var man in men)
                {
                    transform.SetCoordinates(man, transform.ToCoordinates(ship, transform.GetMapCoordinates(man)));
                }

                Assert.That(Aboard(pair, ship, men), Is.EquivalentTo(men), "Precondition: they stand on her.");
            });

            await Until(pair, () => Aboard(pair, ship, men).Count == 0, "They are still on her.");
            await server.WaitAssertion(() =>
            {
                foreach (var man in men)
                {
                    var post = server.System<SharedTransformSystem>().ToWorldPosition(server.EntMan.GetComponent<WGCrewComponent>(man).Post!.Value);
                    Assert.That(GroundTestKit.Off(pair, ship, post), Is.InRange(0.5f, 5f), $"Somebody's post is at {post}.");
                }
            });

            // With nothing to do they stroll about.
            for (var i = 0; i < 60; i++)
            {
                await pair.RunSeconds(1f);
                await server.WaitAssertion(() => Assert.That(OnHer(pair, ship, men), Is.Empty, "Somebody strolls back onto her."));
            }

            await server.WaitPost(() => server.EntMan.DeleteEntity(ship));
            await pair.RunSeconds(2f);
            await server.WaitAssertion(() => Assert.That(men.Select(man => server.EntMan.GetComponent<WGCrewComponent>(man).Post), Is.EquivalentTo(posts.Select(post => (EntityCoordinates?) post)),
                "They don't go back to where they stood."));
        });

        await server.WaitPost(() => server.EntMan.DeleteEntity(ground));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// From the outside of a ship on a planet it is a step down to the ground. It isn't for somebody shut in the hold, nor from a
    /// ship with no ground under her.
    /// </summary>
    [Test]
    public async Task TheWayDownIsFromTheOutsideOnly()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var ent = server.EntMan;
        var (ground, id) = await GroundTestKit.Ground(pair);
        var ship = await GroundTestKit.Land(pair, id, Vector2.Zero, 25, Size);
        var space = await pair.CreateTestMap();
        var (adrift, other) = (await GroundTestKit.Land(pair, space.MapId, new Vector2(40f, 0f), 0, Size), await GroundTestKit.Land(pair, space.MapId, new Vector2(40f, 20f), 0, Size));
        EntityCoordinates down = default;
        await server.WaitAssertion(() =>
        {
            var navigation = server.System<MobNavigationSystem>();
            var ai = server.System<NumobSystem>();
            var transform = server.System<SharedTransformSystem>();
            // A hold with a deck three tiles wide round it.
            for (var x = 3; x <= 20; x++)
            for (var y = 3; y <= 10; y++)
            {
                if (x is 3 or 20 || y is 3 or 10)
                    ent.SpawnAttachedTo("WallSolid", new EntityCoordinates(ship, new Vector2(x + 0.5f, y + 0.5f)));
            }

            var goal = new EntityCoordinates(ground, new Vector2(30.5f, 0.5f));
            var (inside, outside) = (Mob(ship, 11.5f, 6.5f), Mob(ship, 1.5f, 6.5f));
            foreach (var mob in new[] { inside, outside })
            {
                var home = ent.EnsureComponent<MobLeashComponent>(mob);
                (home.Home, home.HomeGrid) = (goal, ground);
            }

            down = navigation.Waypoint(outside, goal, 1f);
            Assert.That(down.EntityId, Is.EqualTo(ground), "Somebody on her deck finds no way down.");
            Assert.That(GroundTestKit.Off(pair, ship, down.Position), Is.InRange(1f, 3f), $"They step down to {down.Position}.");
            Assert.That((down.Position - At(pair, outside)).Length(), Is.LessThan(5f), "That isn't the nearest side.");
            Assert.That(navigation.Waypoint(inside, goal, 1f), Is.EqualTo(goal), "Somebody in the hold steps through the wall.");
            Assert.That(navigation.IsShutIn(inside, goal), Is.True);
            Assert.That(navigation.IsShutIn(outside, goal), Is.False);

            var target = transform.ToMapCoordinates(goal);
            Assert.That(ai.CanWalkTo(outside, target), Is.True, "Somebody on her deck can't go for anybody on the ground.");
            Assert.That(ai.CanWalkTo(inside, target), Is.False, "Somebody in the hold goes for people on the ground.");
            var leash = ent.EnsureComponent<MobLeashComponent>(outside);
            foreach (var home in new[] { ship, adrift })
            {
                (leash.Home, leash.HomeGrid) = (new EntityCoordinates(home, new Vector2(11.5f, 6.5f)), home);
                Assert.That(ai.CanWalkTo(outside, target), Is.False, "Somebody who lives aboard a ship leaves her and can't get back.");
            }

            // Stuck beside her, with her on the right.
            var beside = Vector2.Transform(new Vector2(-0.6f, 7.5f), transform.GetWorldMatrix(ship));
            var stuck = Mob(ground, beside.X, beside.Y);
            var aside = server.System<NPCSteeringSystem>().Aside(stuck, ent.GetComponent<TransformComponent>(stuck), Angle.FromDegrees(25).RotateVec(Vector2.UnitY));
            Assert.That(aside, Is.Not.Null, "Somebody stuck beside her finds nowhere to step.");
            Assert.That(GroundTestKit.Off(pair, ship, aside!.Box.Center), Is.GreaterThan(0f), "Somebody stuck beside her steps aside onto her.");

            var astronaut = Mob(adrift, 1.5f, 12.5f);
            var across = new EntityCoordinates(other, new Vector2(1.5f, 1.5f));
            Assert.That(navigation.Waypoint(astronaut, across, 1f), Is.EqualTo(across), "Somebody steps down from a ship in space.");
            Assert.That(ai.CanWalkTo(astronaut, transform.ToMapCoordinates(across)), Is.False);

            // Fire all along the nearest side.
            var matrix = transform.GetWorldMatrix(ship);
            for (var x = -3; x < 0; x++)
            for (var y = -3; y < 17; y++)
                ent.SpawnAttachedTo("FloorLavaEntity", new EntityCoordinates(ground, Vector2.Transform(new Vector2(x + 0.5f, y + 0.5f), matrix)));
        });

        // What is known of a tile holds for a moment.
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            var late = Mob(ship, 1.5f, 5.5f);
            var round = server.System<MobNavigationSystem>().Waypoint(late, new EntityCoordinates(ground, new Vector2(30.5f, 0.5f)), 1f);
            Assert.That(ent.HasComponent<MobHazardComponent>(late), Is.True, "Precondition: they mind lava.");
            Assert.That(server.System<MobHazardSystem>().IsHazard(late, down), Is.True, "Precondition: the nearest side burns.");
            Assert.That(round.EntityId, Is.EqualTo(ground), "They find no way down on the other sides.");
            Assert.That(server.System<MobHazardSystem>().IsHazard(late, round), Is.False, "They step down into lava.");
        });

        await server.WaitPost(() => ent.DeleteEntity(ground));
        await pair.CleanReturnAsync();

        EntityUid Mob(EntityUid grid, float x, float y) => NumobTestKit.Mob(ent, NumobTestKit.Merc, new EntityCoordinates(grid, new Vector2(x, y)));
    }

    private static async Task<(Entity<WGSquadComponent> Squad, List<EntityUid> Men)> Muster(TestPair pair, EntityUid ground, Vector2 at)
    {
        var server = pair.Server;
        Entity<WGSquadComponent> squad = default!;
        var men = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            squad = server.System<WGSquadSystem>().Form(ground, "common");
            for (var i = 0; i < 4; i++)
            {
                var man = server.System<WGCrewSystem>().SpawnCrewman("WGCrewMarine", new EntityCoordinates(ground, at + new Vector2(i / 2 * -1f, i % 2 * 1f)), "shiptest");
                Assert.That(man, Is.Not.Null);
                server.System<WGSquadSystem>().Join(squad, man!.Value);
                men.Add(man.Value);
            }
        });
        return (squad, men);
    }

    private static Vector2 At(TestPair pair, EntityUid uid) => pair.Server.System<SharedTransformSystem>().GetWorldPosition(uid);

    private static List<EntityUid> Aboard(TestPair pair, EntityUid ship, List<EntityUid> men)
    {
        return men.FindAll(man => pair.Server.EntMan.GetComponent<TransformComponent>(man).GridUid == ship);
    }

    /// <summary>Who stands on her deck, but for those who only touch her edge as they cut a corner.</summary>
    private static List<EntityUid> OnHer(TestPair pair, EntityUid ship, List<EntityUid> men)
    {
        var matrix = pair.Server.System<SharedTransformSystem>().GetInvWorldMatrix(ship);
        return Aboard(pair, ship, men).FindAll(man => new Box2(Vector2.Zero, Size).Enlarged(-0.3f).Contains(Vector2.Transform(At(pair, man), matrix)));
    }

    /// <summary>Lets the world go on until something is so, for a minute and a half of its time at most.</summary>
    private static async Task Until(TestPair pair, Func<bool> so, string what, Action? meanwhile = null)
    {
        var done = false;
        for (var i = 0; i < 360 && !done; i++)
        {
            await pair.RunSeconds(0.25f);
            await pair.Server.WaitAssertion(() =>
            {
                meanwhile?.Invoke();
                done = so();
            });
        }

        Assert.That(done, Is.True, what);
    }
}
