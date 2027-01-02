#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._Mono.Cleanup;
using Content.Server._Mono.GridClaimer;
using Content.Server._WG.Cleanup;
using Content.Server._WG.TidyMagnet;
using Content.Server.Labels;
using Content.Shared._Mono.VendingMachine;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Cleanup;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Cargo.Components;
using Content.Shared.Mind;
using Content.Shared.Paper;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cleanup;

/// <summary>Rubbish and cheap things left on a floor go once they have lain there for long with nobody near; the rest stays.</summary>
[TestFixture]
[TestOf(typeof(WGLitterCleanupSystem))]
public sealed class LitterCleanupTest
{
    private const string Rubbish = "FoodPacketBoritosTrash";
    private const string Clothes = "ClothingUniformJumpsuitColorGrey";

    /// <summary>What the rules make of some real things: rubbish, a cheap thing, or one that stays.</summary>
    [Test]
    public async Task TheRulesSortRealThings()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var expected = new Dictionary<string, string>
        {
            { Rubbish, "rubbish" },
            { "TrashBananaPeel", "rubbish" },
            { "CigaretteSpent", "rubbish" },
            { "FoodTinPeachesTrash", "rubbish" },
            { "SojournHumanRemains", "rubbish" },
            { "WGAnimalBones", "rubbish" },
            { Clothes, "cheap" },
            { "Paper", "cheap" },
            { "CrowbarRed", "cheap" },
            { "FoodPlate", "cheap" },
            { "SpaceCash100", "stays" },
            { "PassengerPDA", "stays" },
            { "OxygenTank", "stays" },
            { "Lighter", "stays" },
            { "Pen", "stays" },
            { "HandLabeler", "stays" },
            { "WGRemains", "stays" },
        };

        await server.WaitAssertion(() =>
        {
            var tidy = server.System<WGTidyMagnetSystem>();
            Assert.Multiple(() =>
            {
                foreach (var (proto, sort) in expected)
                {
                    var item = server.EntMan.SpawnAtPosition(proto, map.GridCoords);
                    var verdict = tidy.JudgeBy(WGLitterCleanupSystem.Rules, item);
                    var found = verdict.Action switch
                    {
                        WGTidyAction.Laser => "rubbish",
                        WGTidyAction.Dispose when verdict.Price <= WGFloorCleanupCVars.LitterValue.DefaultValue => "cheap",
                        _ => "stays",
                    };
                    Assert.That(found, Is.EqualTo(sort), $"{proto}, worth {verdict.Price}, is sorted wrongly.");
                    server.EntMan.DeleteEntity(item);
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Rubbish goes wherever it came from, a cheap thing only if somebody brought it there. What was there from the start,
    /// what is dear, bought, labelled, written on or holds something, and what is on a table stays. Moving a thing starts
    /// its wait again. A dry run counts each thing once and deletes nothing.
    /// </summary>
    [Test]
    public async Task OnlyRubbishAndCheapThingsSomebodyLeftGo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var litter = server.System<WGLitterCleanupSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();
        var floor = map.Grid.Owner;
        var goes = new Dictionary<string, EntityUid>();
        var stays = new Dictionary<string, EntityUid>();
        var brought = new List<EntityUid>();
        EntityUid moved = default, knocked = default, onTable = default;
        var nextTile = 0;

        await PlanetFixture.LayTiles(pair, floor, Vector2i.Zero, new Vector2i(60, 3));
        await SetUp(pair, 1f);
        await server.WaitAssertion(() =>
        {
            entMan.SpawnAttachedTo("Table", At(floor, 59));
            stays["rubbish that was there from the start"] = Put(Rubbish);
            stays["clothes that were there from the start"] = Put(Clothes);
            stays["clothes that were there and got knocked about"] = knocked = Put(Clothes);

            goes["rubbish"] = Bring(Rubbish);
            goes["clothes"] = Bring(Clothes);
            goes["blank paper"] = Bring("Paper");
            goes["clothes moved a while ago"] = moved = Bring(Clothes);

            var dear = stays["dear clothes"] = Bring(Clothes);
            entMan.GetComponent<StaticPriceComponent>(dear).Price = WGFloorCleanupCVars.LitterValue.DefaultValue + 1;
            entMan.AddComponent<VendingMachinePurchaseComponent>(stays["bought clothes"] = Bring(Clothes));
            server.System<LabelSystem>().Label(stays["labelled clothes"] = Bring(Clothes), "Mine");
            var note = stays["a note"] = Bring("Paper");
            server.System<PaperSystem>().SetContent((note, entMan.GetComponent<PaperComponent>(note)), "Back at six.");
            stays["clothes on a table"] = onTable = Bring(Clothes);

            var bag = stays["a bag with something in it"] = Bring("ClothingBackpack");
            var bagged = stays["rubbish in a bag"] = entMan.SpawnAttachedTo(Rubbish, entMan.GetComponent<TransformComponent>(bag).Coordinates);
            Assert.That(server.System<SharedStorageSystem>().Insert(bag, bagged, out _, playSound: false), Is.True);
        });

        // The first look takes what is there for part of the place.
        await Pass(pair);
        await server.WaitPost(() =>
        {
            foreach (var item in brought)
            {
                xforms.SetCoordinates(item, At(floor, item == onTable ? 59 : nextTile++));
            }

            goes["rubbish made there"] = Put(Rubbish);
            goes["remains searched there"] = Put("SojournHumanRemains");
            stays["clothes made there"] = Put(Clothes);
        });

        await Pass(pair);
        await server.WaitPost(() =>
        {
            foreach (var item in new[] { moved, knocked })
            {
                xforms.SetCoordinates(item, At(floor, nextTile++));
            }
        });

        var counted = litter.WouldTake;
        await Pass(pair);
        Assert.That(litter.WouldTake - counted, Is.EqualTo(goes.Count - 1), "The dry run counted the wrong things.");

        await Pass(pair);
        Assert.That(litter.WouldTake - counted, Is.EqualTo(goes.Count), "The dry run didn't count what was moved, or counted something twice.");
        await server.WaitAssertion(() =>
        {
            Assert.That(goes.Where(entry => entMan.Deleted(entry.Value)).Select(entry => entry.Key), Is.Empty, "A dry run deleted something.");
            server.CfgMan.SetCVar(WGFloorCleanupCVars.LitterDryRun, false);
        });

        await Pass(pair);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(goes.Where(entry => !entMan.Deleted(entry.Value)).Select(entry => entry.Key), Is.Empty, "Left lying.");
                Assert.That(stays.Where(entry => entMan.Deleted(entry.Value)).Select(entry => entry.Key), Is.Empty, "Deleted.");
            });
        });

        await pair.CleanReturnAsync();
        return;

        // Spawns a thing on the floor.
        EntityUid Put(string proto) => entMan.SpawnAttachedTo(proto, At(floor, nextTile++));

        // Spawns a thing off the floor that somebody leaves there later.
        EntityUid Bring(string proto)
        {
            brought.Add(entMan.SpawnAttachedTo(proto, new EntityCoordinates(map.MapUid, new Vector2(500f + brought.Count * 2f, 0f))));
            return brought[^1];
        }
    }

    /// <summary>
    /// Somebody near keeps litter. Once a player has gone, rubbish goes at the next look and clothes wait again from when
    /// they left. A ghost only keeps things for as long as it is there.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task SomebodyNearKeepsLitter(bool ghost)
    {
        const float wait = 4f;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var minds = server.System<SharedMindSystem>();
        var map = await pair.CreateTestMap();
        var floor = map.Grid.Owner;
        EntityUid rubbish = default, clothes = default, body = default, mind = default;

        await PlanetFixture.LayTiles(pair, floor, Vector2i.Zero, new Vector2i(10, 3));
        await SetUp(pair, wait, dryRun: false);
        await server.WaitPost(() =>
        {
            rubbish = entMan.SpawnAttachedTo(Rubbish, new EntityCoordinates(map.MapUid, new Vector2(500f, 0f)));
            clothes = entMan.SpawnAttachedTo(Clothes, new EntityCoordinates(map.MapUid, new Vector2(502f, 0f)));
        });
        await Pass(pair, 20);

        if (ghost)
            body = await PlanetFixture.AttachViewer(pair, floor, At(floor, 8).Position, "MobObserver");

        await server.WaitPost(() =>
        {
            if (!ghost)
            {
                // A body whose player isn't connected, which counts like any other.
                body = entMan.SpawnAttachedTo("MobHuman", At(floor, 8));
                mind = minds.CreateMind(null).Owner;
                minds.TransferTo(mind, body);
            }

            server.System<SharedTransformSystem>().SetCoordinates(rubbish, At(floor, 2));
            server.System<SharedTransformSystem>().SetCoordinates(clothes, At(floor, 4));
        });
        await Pass(pair, pair.SecondsToTicks(wait + 0.5f));
        await Pass(pair, 20);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(rubbish) || entMan.Deleted(clothes), Is.False, "Litter went with somebody near.");
            if (ghost)
            {
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            }
            else
            {
                minds.TransferTo(mind, null, createGhost: false);
                entMan.DeleteEntity(mind);
            }

            entMan.DeleteEntity(body);
        });

        await Pass(pair, 20);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(rubbish), Is.True, "Rubbish stayed once they had gone.");
            Assert.That(entMan.Deleted(clothes), Is.EqualTo(ghost));
        });

        await Pass(pair, pair.SecondsToTicks(wait));
        await Pass(pair, 20);
        await server.WaitAssertion(() => Assert.That(entMan.Deleted(clothes), Is.True, "The clothes stayed though nobody was near for the whole wait."));
        await pair.CleanReturnAsync();
    }

    /// <summary>What is due is judged as it is then: a wait made longer since counts for it, and moved it stays.</summary>
    [Test]
    public async Task WhatChangedSinceItWasListedCounts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var floor = map.Grid.Owner;
        EntityUid left = default, moved = default;

        await PlanetFixture.LayTiles(pair, floor, Vector2i.Zero, new Vector2i(10, 3));
        await SetUp(pair, 1f, dryRun: false);
        await Pass(pair);
        await server.WaitPost(() =>
        {
            left = entMan.SpawnAttachedTo(Rubbish, At(floor, 2));
            moved = entMan.SpawnAttachedTo(Rubbish, At(floor, 5));
        });
        await Pass(pair);

        // One tick begins a look, the next one lists what is due, and the one after that judges it.
        await Pass(pair, 2);
        await server.WaitPost(() => server.CfgMan.SetCVar(WGFloorCleanupCVars.LitterMinutes, 10f));
        await Run(pair, 30);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(left) || entMan.Deleted(moved), Is.False, "Litter went before the longer wait was over.");
            server.CfgMan.SetCVar(WGFloorCleanupCVars.LitterMinutes, 1f / 60f);
        });

        await Pass(pair, 2);
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(moved, At(floor, 8)));
        await Run(pair, 30);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(left), Is.True, "Precondition: what was listed is judged by now.");
            Assert.That(entMan.Deleted(moved), Is.False, "Litter went though it had just been moved.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Nothing goes off a hull that is owned, claimed, protected or that somebody built on. What lies on one when it becomes
    /// nobody's is part of it from then on.
    /// </summary>
    [Test]
    public async Task OnlyFloorsThatAreNobodysAreCleaned()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var hulls = new Dictionary<string, EntityUid>();
        var rubbish = new Dictionary<string, EntityUid>();

        await SetUp(pair, 1f, dryRun: false);
        foreach (var name in new[] { "nobody's", "visited", "owned", "claimed", "protected", "built on" })
        {
            await server.WaitPost(() =>
            {
                hulls[name] = server.System<SharedMapSystem>().CreateGridEntity(map.MapId).Owner;
                server.System<SharedTransformSystem>().SetLocalPosition(hulls[name], new Vector2(0f, hulls.Count * 100f));
            });
            await PlanetFixture.LayTiles(pair, hulls[name], Vector2i.Zero, new Vector2i(4, 4));
        }

        await server.WaitPost(() =>
        {
            var sweep = server.System<WGHullSweepSystem>();
            sweep.MarkTouched(hulls["visited"]);
            sweep.MarkTouched(hulls["built on"], lasting: true);
            entMan.AddComponent<ShuttleDeedComponent>(hulls["owned"]);
            entMan.AddComponent<ClaimableGridComponent>(hulls["claimed"]).ClaimedBy.Add(hulls["claimed"]);
            entMan.AddComponent<CleanupImmuneComponent>(hulls["protected"]);
        });

        await Pass(pair);
        await server.WaitPost(() =>
        {
            foreach (var (name, hull) in hulls)
            {
                rubbish[name] = entMan.SpawnAttachedTo(Rubbish, At(hull, 1));
            }
        });
        await Pass(pair);
        await Pass(pair);
        await server.WaitAssertion(() =>
        {
            Assert.That(rubbish.Where(entry => entMan.Deleted(entry.Value)).Select(entry => entry.Key), Is.EquivalentTo(new[] { "nobody's", "visited" }));
            entMan.RemoveComponent<ShuttleDeedComponent>(hulls["owned"]);
        });

        await Pass(pair);
        EntityUid later = default;
        await server.WaitPost(() => later = entMan.SpawnAttachedTo(Rubbish, At(hulls["owned"], 3)));
        await Pass(pair);
        await Pass(pair);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(rubbish["owned"]), Is.False, "What its owner left lying went as soon as they gave the ship up.");
            Assert.That(entMan.Deleted(later), Is.True, "Nothing goes off a hull that is nobody's again.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The middle of a floor's tile in the second row.</summary>
    private static EntityCoordinates At(EntityUid floor, int x)
    {
        return new EntityCoordinates(floor, new Vector2(x + 0.5f, 1.5f));
    }

    /// <summary>Has litter go after so many seconds, and the next look at every floor be the first.</summary>
    private static async Task SetUp(TestPair pair, float wait, bool dryRun = true)
    {
        // At zero it forgets every floor it has looked at, this test's own too.
        await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(WGFloorCleanupCVars.LitterMinutes, 0f));
        await Run(pair, 2);
        await pair.Server.WaitPost(() =>
        {
            var cfg = pair.Server.CfgMan;
            cfg.SetCVar(WGFloorCleanupCVars.LitterMinutes, wait / 60f);
            cfg.SetCVar(WGFloorCleanupCVars.LitterBudgetMs, 5f);
            cfg.SetCVar(WGFloorCleanupCVars.LitterDryRun, dryRun);
        });
    }

    /// <summary>Looks over every floor and judges what is due, in the first of so many ticks; by default more than a second's.</summary>
    private static async Task Pass(TestPair pair, int ticks = 45)
    {
        await pair.Server.WaitPost(pair.Server.System<WGLitterCleanupSystem>().PassNow);
        await Run(pair, ticks);
    }

    private static Task Run(TestPair pair, int ticks)
    {
        return pair.Settings.Connected ? pair.RunTicksSync(ticks) : pair.Server.WaitRunTicks(ticks);
    }
}
