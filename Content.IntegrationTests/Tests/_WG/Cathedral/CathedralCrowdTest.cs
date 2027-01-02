#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Numob;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The garrison against a crowd: what it carries, when its dead are replaced, and who counts.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralCrowd))]
public sealed class CathedralCrowdTest
{
    /// <summary>A squad that is dead to the last stays so with 30 people on the Shard and is back on the next stroke with 150.</summary>
    [Test]
    public async Task SquadsComeBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var (viewer, men, squad) = await watch.MeetSquad();
        var ground = new Entity<WGTimetableComponent>(watch.Ground, watch.Table);
        var table = server.System<WGTimetableSystem>();
        var mobs = server.System<MobStateSystem>();
        var world = server.System<WGCathedralWorldSystem>();
        var lines = Enumerable.Range(watch.Table.Table!.LineOf(squad), men.Count).ToArray();
        EntityUid gate = default;
        long breath = 0;
        await server.WaitAssertion(() =>
        {
            gate = CathedralTestGround.Gate(watch.Ent, WGCathedralPhase.Up, null);
            Assert.That(world.Crowd(), Is.EqualTo(1), "The one visitor doesn't count.");
            // He stays one of them: a stranger beside five dead would be in a cell before the second stroke.
            watch.Ent.EnsureComponent<WGChoirMemberComponent>(viewer);
            Assert.That(world.Crowd(), Is.Zero, "One of the Choir counts.");

            CathedralTestGround.Crowd(watch.Ent, gate, 30);
            foreach (var man in men)
                mobs.ChangeMobState(man, MobState.Dead);
            Assert.That(lines.All(line => watch.Table.Gone[line]), Is.True);
            breath = WGCathedralBreath.Count(watch.Now);
        });
        // Past the look that belongs to the stroke.
        Assert.That(await watch.Until(() => WGCathedralBreath.Count(watch.Now) >= breath + 2 && WGCathedralBreath.At(watch.Now) > 5, 160), Is.True);
        await server.WaitAssertion(() =>
        {
            Assert.That(lines.All(line => watch.Table.Gone[line]), Is.True, "They come back for a few.");
            CathedralTestGround.Crowd(watch.Ent, gate, 150);
            breath = WGCathedralBreath.Count(watch.Now);
        });
        Assert.That(await watch.Until(() => lines.All(line => table.IsAway(ground, line)), 80), Is.True, "They never come back.");
        await server.WaitAssertion(() =>
        {
            Assert.That(WGCathedralBreath.Count(watch.Now), Is.EqualTo(breath + 1));
            Assert.That(WGCathedralBreath.At(watch.Now), Is.LessThan(3), "They don't wait for the stroke.");
            Assert.That(men.All(man => watch.Ent.EntityExists(man)), Is.True, "Their bodies are gone.");
            watch.Ent.DeleteEntity(gate);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Each of a squad carries and wears his own. Whoever takes up a gun puts his mace away and doesn't drop it.</summary>
    [Test]
    public async Task WhatTheyCarry()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var (_, men, squad) = await watch.MeetSquad();
        var garrison = server.System<WGCathedralGarrisonSystem>();
        var hands = server.System<SharedHandsSystem>();
        var inventory = server.System<InventorySystem>();
        var weapons = server.System<MobInventorySystem>();
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                for (var i = 0; i < men.Count; i++)
                {
                    var gear = Gear(i);
                    Assert.That(Has(men[i]), Is.SupersetOf(gear.Equipment.Values.Concat(gear.Inhand).Select(item => item.Id)), $"{gear.ID}");
                }
            });
            foreach (var i in new[] { 2, 4 })
            {
                var (man, second) = (men[i], Gear(i).Inhand[0].Id);
                Assert.That(Gear(i).Equipment["back"].Id, Is.EqualTo("WGCathedralLongGun"));
                weapons.TryHolster(man);
                Assert.That(weapons.TryDraw(man), Is.True);
                var gun = hands.GetActiveItem(man);
                Assert.That(Id(gun), Is.EqualTo("WGCathedralLongGun"));
                Assert.That(watch.Ent.GetComponent<WieldableComponent>(gun!.Value).Wielded, Is.True, "He has a hand full of something else.");
                Assert.That(Has(man), Does.Contain(second), "He dropped it.");
                weapons.TryHolster(man);
                Assert.That(hands.EnumerateHeld(man), Is.Empty);
                Assert.That(Has(man), Is.SupersetOf(new[] { "WGCathedralLongGun", second }));
            }
        });
        await pair.CleanReturnAsync();
        return;

        StartingGearPrototype Gear(int rank) => server.ProtoMan.Index(garrison.Outfit(squad, rank));

        string? Id(EntityUid? uid) => uid is { } item ? watch.Ent.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID : null;

        // What somebody holds and has on.
        string?[] Has(EntityUid man)
        {
            return inventory.GetHandOrInventoryEntities(man).Select(item => Id(item)).ToArray();
        }
    }

    /// <summary>Between them the first few squads have all there is, no two of a squad are alike, and everybody has in every round what he had in the last.</summary>
    [Test]
    public async Task EverythingIsDealtOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var garrison = server.System<WGCathedralGarrisonSystem>();
            var rules = server.System<WGCathedralWorldSystem>().Rules;
            var all = rules.Lanterns.Concat(rules.LongArms).Concat(rules.HeavyArms).Concat(rules.Guns).ToList();
            string[] Squad(int squad) => Enumerable.Range(0, WGCathedralTimetable.SquadSize).Select(rank => garrison.Outfit(squad, rank).Id).ToArray();
            Assert.Multiple(() =>
            {
                Assert.That(all.Select(one => one.Id), Is.Unique);
                Assert.That(Enumerable.Range(0, 4).SelectMany(Squad).Distinct(), Is.EquivalentTo(all.Select(one => one.Id)), "Something isn't seen in the first four squads.");
                for (var squad = -1; squad < WGCathedralTimetable.Squads; squad++)
                {
                    var has = Squad(squad);
                    Assert.That(has, Is.Unique, $"Two in squad {squad} are alike.");
                    Assert.That(Squad(squad), Is.EqualTo(has), $"Squad {squad} has something else the next time.");
                    Assert.That(rules.Lanterns, Does.Contain(garrison.Outfit(squad, 0)));
                }

                // The lamp is in one hand, so what is in the other can't be for two.
                foreach (var one in rules.Lanterns.Select(id => server.ProtoMan.Index(id)))
                {
                    Assert.That(one.Inhand.Select(item => item.Id), Does.Contain("WGBeadleLantern"), one.ID);
                    Assert.That(one.Inhand.Any(item => server.ProtoMan.Index(item).HasComp<WieldableComponent>(server.EntMan.ComponentFactory)), Is.False, $"{one.ID}: he drops the lantern.");
                }
            });
        });
        await pair.CleanReturnAsync();
    }
}
