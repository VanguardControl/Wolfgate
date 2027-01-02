#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.Client._WG.Cathedral.Sight;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.World;
using Content.Server.Chat.Systems;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared._WG.Cathedral;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.Chat;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>Those who are on the Wall, outside: the people in the close and the stones in the yards.</summary>
[TestFixture]
[TestOf(typeof(WGStandingSystem))]
[TestOf(typeof(WGHeadstoneSystem))]
public sealed class CathedralCloseTest
{
    private const string Ada = "Ada Marsh", Ben = "Ben Harrow", Ida = "Ida Thorne", Cora = "Cora Finch";

    /// <summary>Whoever was lost waits outside under their own name until one of the Choir calls them in, one of them each time.</summary>
    [Test]
    public async Task TheyWaitByName()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var (server, client) = (pair.Server, pair.Client);
        var ent = server.EntMan;
        var transform = ent.System<SharedTransformSystem>();
        var names = ent.System<MetaDataSystem>();
        var standing = ent.System<WGStandingSystem>();
        var pews = ent.System<WGCathedralPewSystem>();
        var round = ent.System<GameTicker>().RoundId;
        var db = server.ResolveDependency<IServerDbManager>();
        await db.SetCathedralFateAsync(Ada, round - 2, WGFate.Fell, "test");
        await db.SetCathedralFateAsync(Ida, round - 2, WGFate.Choir, "test");
        await db.SetCathedralFateAsync(Ben, round - 1, WGFate.Remade, "test");
        await db.SetCathedralFateAsync(Ada, round - 1, WGFate.Fell, "test");
        await db.SetCathedralFateAsync(Cora, round, WGFate.Fell, "test");
        var lost = await db.GetCathedralLostAsync(round, 5000);
        Assert.That(lost.Where(name => name is Ada or Ben or Ida or Cora), Is.EqualTo(new[] { Ada, Ben }), "Each once, the first of them first, none of the Choir and none of this round.");
        Assert.That(await db.GetCathedralLostAsync(round, 1), Is.EqualTo(new[] { lost[^1] }), "Of too many it is the latest that are kept.");

        var (_, ground) = await CathedralWorldTest.Build(pair, 3, begun: true);
        var layer = ent.GetComponent<WGCathedralLayerComponent>(ground);
        var place = -1;
        await CathedralTestGround.Done(pair, () => (place = Enumerable.Range(WGStanding.First, lost.Count).FirstOrDefault(one => standing.At(one)?.Name == Ada, -1)) >= 0);
        Assert.That(place, Is.GreaterThanOrEqualTo(0), "She doesn't wait there.");
        Entity<WGCathedralNaveComponent> nave = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(standing.At(7), Is.EqualTo((ent.System<WGHeadstoneSystem>().MadeUp(7), false)));
            Assert.That(standing.At(place), Is.EqualTo((Ada, false)));
            Assert.That(pews.TryGet(out var found), Is.True);
            nave = found!.Value;
        });
        // A small Wall has a seat inside for everybody on it.
        await CathedralTestGround.Done(pair, () => Seats(Ada).Any() && Seats(Ben).Any());
        var tile = WGStanding.Tile(place);
        var viewer = await PlanetFixture.AttachViewer(pair, ground, layer.Centre + tile + new Vector2(0.5f, -1.5f));
        await PlanetFixture.RunWorldSeconds(pair, 6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(layer.Standing, Is.GreaterThanOrEqualTo(WGStanding.First + lost.Count));
            Assert.That(layer.Empty, Does.Contain(place), "She sits inside and stands outside.");
            Assert.That(layer.Empty, Is.Ordered);
            names.SetEntityName(viewer, Ada);
            foreach (var seat in Seats(Ada).Concat(Seats(Ben)).ToList())
                pews.Clear(nave, (seat, ent.GetComponent<WGCathedralPewComponent>(seat)));
        });
        await PlanetFixture.RunWorldSeconds(pair, 6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(layer.Empty, Does.Not.Contain(place), "Nobody stands in her place.");
            Assert.That(ent.GetComponent<WGShutEyesComponent>(viewer).Hollows, Is.EqualTo(tile), "It isn't her own place.");
        });

        // Nobody is told who it is that they can't see.
        await Ask();
        Assert.That(Told(), Is.Null);
        await server.WaitPost(() => ent.EventBus.RaiseLocalEvent(viewer, new WGCathedralShutEyesActionEvent { Performer = viewer }));
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await Ask();
        Assert.That(Told(), Is.EqualTo(Text("wg-cathedral-close-you")));
        await server.WaitPost(() => names.SetEntityName(viewer, "Somebody Else"));
        await Ask();
        Assert.That(Told(), Is.EqualTo(Text("wg-cathedral-close-waiting", ("name", Ada))));

        // Called in by one of the Choir, at the door, while it is up, and no other after her.
        await server.WaitAssertion(() =>
        {
            Speak($"{Ada}, they're ready for you.");
            Assert.That(Seats(Ada), Is.Empty, "A visitor calls her in.");
            ent.EnsureComponent<WGChoirMemberComponent>(viewer);
            Speak($"{Ada}, they're ready for you.");
            Assert.That(Seats(Ada), Is.Empty, "She hears it from out there.");
            transform.SetCoordinates(viewer, new EntityCoordinates(ground, layer.Centre + WGStanding.Porch - new Vector2(0f, 3f)));
            Speak($"{Ada}, they're ready for you.");
            Assert.That(Seats(Ada), Is.Empty, "She goes in while it is under.");
            var world = ent.Spawn();
            var up = ent.AddComponent<WGCathedralWorldComponent>(world);
            typeof(WGCathedralWorldComponent).GetField(nameof(WGCathedralWorldComponent.Phase))!.SetValue(up, WGCathedralPhase.Up);
            var door = ent.AllEntities<WGOneWayDoorComponent>().Where(one => !one.Comp.Toll && ent.GetComponent<TransformComponent>(one).MapUid == ground)
                .MinBy(one => (transform.GetWorldPosition(one) - transform.GetWorldPosition(viewer)).LengthSquared());
            Assert.That(ent.System<ExamineSystemShared>().GetExamineText(door, viewer).ToString(), Does.Contain(server.ResolveDependency<ILocalizationManager>().GetString("wg-cathedral-close-door")));
            Speak("Ada, they're ready for you.");
            Assert.That(Seats(Ada), Is.Empty, "Half a name is enough.");
            Speak($"{Ada.ToUpperInvariant()}, they're ready for you.");
            Assert.That(Seats(Ada).Count(), Is.EqualTo(1), "She doesn't hear it.");
            Assert.That(layer.Empty, Does.Contain(place));
            Assert.That(ent.GetComponent<DoorComponent>(door).State, Is.Not.EqualTo(DoorState.Closed), "The door stays shut.");
            Speak($"{Ben}, you as well.");
            Assert.That(Seats(Ben), Is.Empty, "Another goes in after her.");
            ent.DeleteEntity(world);
        });
        var shut = false;
        await CathedralTestGround.Done(pair, () => shut = Doors().All(door => door.Comp.State == DoorState.Closed));
        Assert.That(shut, Is.True, "Nothing shuts them again.");
        await pair.CleanReturnAsync();
        return;

        IEnumerable<Entity<DoorComponent>> Doors() => ent.AllEntities<DoorComponent>().Where(one => ent.HasComponent<WGOneWayDoorComponent>(one) && ent.GetComponent<TransformComponent>(one).MapUid == ground);

        IEnumerable<EntityUid> Seats(string name) => nave.Comp!.Seats.Where(seat => ent.GetComponentOrNull<WGCathedralPewComponent>(seat)?.Sitter?.Name == name);

        void Speak(string text) => ent.System<ChatSystem>().TrySendInGameICMessage(viewer, text, InGameICChatType.Speak, ChatTransmitRange.Normal, ignoreActionBlocker: true);

        string Text(string id, params (string, object)[] args) => client.ResolveDependency<ILocalizationManager>().GetString(id, args);

        // What the player reads over her head.
        string? Told()
        {
            var system = client.System<WGCathedralCloseSystem>();
            var read = (Dictionary<Vector2i, string>) typeof(WGCathedralCloseSystem).GetField("_names", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(system)!;
            return read.GetValueOrDefault(tile);
        }

        async Task Ask()
        {
            await PlanetFixture.RunWorldSeconds(pair, 0.6f);
            await client.WaitPost(() => client.EntMan.EntityNetManager!.SendSystemNetworkMessage(new WGStandingAskEvent(tile)));
            await PlanetFixture.RunWorldSeconds(pair, 0.6f);
        }
    }

    /// <summary>Those who died this round have the stones that waited for them. The rest have others' names, and one that has come home has been ground off.</summary>
    [Test]
    public async Task TheStonesSaySo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var ent = server.EntMan;
        var loc = server.ResolveDependency<ILocalizationManager>();
        var stones = ent.System<WGHeadstoneSystem>();
        var rites = ent.System<WGCathedralSystem>();
        var transform = ent.System<SharedTransformSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        await db.SetCathedralFateAsync(Ada, ent.System<GameTicker>().RoundId - 1, WGFate.Fell, "test");
        var (_, ground) = await CathedralWorldTest.Build(pair, 3, begun: true);
        var land = ent.GetComponent<WGCathedralLandComponent>(ground);
        var plan = land.Plan!;
        await CathedralTestGround.Done(pair, () => rites.Wall.Contains(Ada));

        List<Vector2i> all = new(), waiting = new();
        Vector2i hers = default;
        await server.WaitAssertion(() =>
        {
            all = plan.Cells.Where(cell => cell.Value == WGCathedralCell.YardGrave).Select(cell => cell.Key).ToList();
            waiting = Enumerable.Range(0, plan.Chapels.Length).SelectMany(chapel => stones.WaitingAt(plan, chapel)).ToList();
            Assert.That(waiting, Has.Count.EqualTo(plan.Chapels.Length * WGHeadstoneSystem.Waiting), "There are too few stones by the chapels.");
            Assert.That(waiting.Distinct().Count(), Is.EqualTo(waiting.Count));
            Assert.That(waiting.Select(tile => stones.Read(plan, tile)), Has.All.EqualTo((string.Empty, WGHeadstoneState.Blank)));
            var others = all.Except(waiting).ToList();
            Assert.That(others.Select(tile => stones.Read(plan, tile)), Has.All.Matches<(string Name, WGHeadstoneState State)>(one => one is { State: WGHeadstoneState.Old, Name.Length: > 3 }));
            hers = others.Single(tile => stones.Read(plan, tile).Name == Ada);
        });

        // A death goes on a stone once it is on the Wall.
        var viewer = await PlanetFixture.AttachViewer(pair, ground, land.Origin + hers + new Vector2(0.5f, -0.5f));
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Say(hers, viewer), Does.Contain(loc.GetString("wg-cathedral-stone-old", ("name", Ada))));
            ent.System<MetaDataSystem>().SetEntityName(viewer, Ada);
            Assert.That(Say(hers, viewer), Does.Contain(loc.GetString("wg-cathedral-stone-yours")));
            rites.CameHome(Ada);
            Assert.That(stones.Read(plan, hers).State, Is.EqualTo(WGHeadstoneState.Gone));
            Assert.That(Say(hers, viewer), Does.Contain(loc.GetString("wg-cathedral-stone-gone")));
            ent.System<MetaDataSystem>().SetEntityName(viewer, Cora);
            ent.System<MobStateSystem>().ChangeMobState(viewer, MobState.Dead);
        });
        await PlanetFixture.RunWorldSeconds(pair, 32f);
        await server.WaitAssertion(() =>
        {
            var fresh = waiting.Where(tile => stones.Read(plan, tile).State == WGHeadstoneState.Fresh).ToList();
            Assert.That(fresh, Has.Count.EqualTo(1), "There is no stone for them.");
            Assert.That(stones.Read(plan, fresh[0]).Name, Is.EqualTo(Cora));
            Assert.That(Enumerable.Range(0, plan.Chapels.Length).Select(chapel => stones.WaitingAt(plan, chapel).First()), Does.Contain(fresh[0]), "Another stone was nearer.");
        });
        await pair.CleanReturnAsync();
        return;

        string Say(Vector2i tile, EntityUid who)
        {
            var stone = ent.AllEntities<WGHeadstoneComponent>().Single(one => ent.GetComponent<TransformComponent>(one).MapUid == ground && transform.GetWorldPosition(one).Floored() == land.Origin + tile);
            return ent.System<ExamineSystemShared>().GetExamineText(stone, who).ToString();
        }
    }
}
