#nullable enable
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.IntegrationTests.Tests._WG.ChatFormatting;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._Corvax.Respawn;
using Content.Server._WG.Cathedral;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Returned;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Chat.Systems;
using Content.Server.EUI;
using Content.Server.Ghost;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Returned;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Storage;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>Coming back to the Shard after a death: when, as what, and that nobody can tell.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralReturnedSystem))]
public sealed class CathedralReturnedTest
{
    [Test]
    public async Task AGhostReturns()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var returns = entMan.System<WGCathedralReturnedSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var mobs = entMan.System<MobStateSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        var layer = entMan.GetComponent<WGCathedralLayerComponent>(ground);
        var died = EntityUid.Invalid;
        System.TimeSpan? respawn = null;
        await server.WaitAssertion(() =>
        {
            var session = pair.Player!;
            died = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, layer.Centre + new Vector2(0.5f, -20.5f)));
            var mind = minds.CreateMind(session.UserId, "Test Subject");
            minds.TransferTo(mind, died);
            Assert.That(session.AttachedEntity, Is.EqualTo(died));
            Assert.That(returns.TryReturn(session, WGReturnAs.Pilgrim), Is.Null, "The living can come back.");
            mobs.ChangeMobState(died, MobState.Dead);
            respawn = entMan.System<RespawnSystem>().GetRespawnTime(session.UserId);
            Assert.That(entMan.System<GhostSystem>().OnGhostAttempt(mind, canReturnGlobal: true, forced: true), Is.True);
            Assert.That(entMan.HasComponent<GhostComponent>(session.AttachedEntity), Is.True);
            Assert.That(returns.TryReturn(session, WGReturnAs.Pilgrim), Is.Null, "They needn't wait.");
            returns.After = System.TimeSpan.Zero;
        });
        await pair.RunTicksSync(10);

        var body = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            var session = pair.Player!;
            var (pilgrims, _) = returns.Places();
            Assert.That(pilgrims, Is.EqualTo(3));
            var made = returns.TryReturn(session, WGReturnAs.Pilgrim);
            Assert.That(made, Is.Not.Null, "They may not come back.");
            body = made!.Value;
            Assert.That(session.AttachedEntity, Is.EqualTo(body));
            Assert.That(returns.Places().Pilgrims, Is.EqualTo(2));
            Assert.That(entMan.EntityExists(died), Is.True);
            Assert.That(entMan.System<RespawnSystem>().GetRespawnTime(session.UserId), Is.EqualTo(respawn), "It touches the time they can respawn.");
        });

        // To the Shard they are one of its own, and to anybody who looks at them as well.
        var other = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            var table = entMan.GetComponent<WGTimetableComponent>(ground);
            other = entMan.System<WGTimetableSystem>().MakePilgrim((ground, table), 11, new EntityCoordinates(ground, layer.Centre + new Vector2(-1f, -20.5f)));
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        var answered = new List<EntityUid>();
        var heard = entMan.System<WGChatStyleObserver>();
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGCathedralVisitorComponent>(body), Is.False, "They are wondered about.");
            Assert.That(entMan.HasComponent<WGDriftComponent>(body), Is.False);
            Assert.That(entMan.GetComponent<WGShutEyesComponent>(body).Shut, Is.True);
            Assert.That(entMan.GetComponent<WGPilgrimComponent>(body).EyesOpen, Is.False);

            var looker = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, layer.Centre + new Vector2(1f, -21.5f)));
            var examine = entMan.System<ExamineSystemShared>();
            Assert.That(entMan.GetComponent<MetaDataComponent>(body).EntityName, Is.EqualTo(entMan.GetComponent<MetaDataComponent>(other).EntityName));
            Assert.That(entMan.GetComponent<MetaDataComponent>(body).EntityDescription, Is.EqualTo(entMan.GetComponent<MetaDataComponent>(other).EntityDescription));
            Assert.That(Said(examine.GetExamineText(body, looker).ToString()), Is.EqualTo(Said(examine.GetExamineText(other, looker).ToString())), "Looking at them gives them away.");
            entMan.DeleteEntity(other);

            // They answer to the word with the others.
            var here = server.ResolveDependency<ILocalizationManager>().GetString("wg-cathedral-word-here");
            heard.Spoke = said =>
            {
                if (said.Message == here)
                    answered.Add(said.Source);
            };
            entMan.System<SharedTransformSystem>().SetCoordinates(looker, entMan.GetComponent<TransformComponent>(body).Coordinates);
            entMan.System<ChatSystem>().TrySendInGameICMessage(looker, "This is the Coda.", InGameICChatType.Speak, ChatTransmitRange.Normal, ignoreActionBlocker: true);
        });
        await CathedralTestGround.Done(pair, () => answered.Contains(body));
        await server.WaitPost(() => heard.Spoke = null);
        Assert.That(answered, Does.Contain(body), "They stand there with their mouth shut.");

        // On the stroke they stand still with the rest, until they stop keeping time.
        await UntilStroke(pair);
        await server.WaitAssertion(() =>
        {
            var keeps = entMan.GetComponent<WGKeepsTimeComponent>(body);
            Assert.That(keeps.Held, Is.True, "They miss the stroke.");
            Assert.That(entMan.System<ActionBlockerSystem>().CanMove(body), Is.False);
            keeps.On = false;
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGKeepsTimeComponent>(body).Held, Is.False, "They can't stop keeping time.");
            // They may have woken on a seat.
            entMan.System<SharedBuckleSystem>().TryUnbuckle(body, body, popup: false);
            Assert.That(entMan.System<ActionBlockerSystem>().CanMove(body), Is.True, "Something else keeps them.");

            // Dying as a pilgrim is no death of theirs.
            mobs.ChangeMobState(body, MobState.Dead);
            Assert.That(entMan.System<RespawnSystem>().GetRespawnTime(pair.Player!.UserId), Is.EqualTo(respawn), "Another life makes them wait longer.");

            // However often they come back, the body they lived in is still theirs.
            Assert.That(minds.TryGetMind(pair.Player!, out var another, out _), Is.True);
            Assert.That(entMan.System<GhostSystem>().OnGhostAttempt(another, canReturnGlobal: true, forced: true), Is.True);
            var again = returns.TryReturn(pair.Player!, WGReturnAs.Pilgrim);
            Assert.That(again, Is.Not.Null, "They may not come back twice.");
            Assert.That(again, Is.Not.EqualTo(body));
            Assert.That(entMan.GetComponent<WGCathedralReturnedComponent>(again!.Value).Was, Is.EqualTo("Test Subject"));
            Assert.That(Questions(server, pair.Player!), Is.Empty);
            mobs.ChangeMobState(died, MobState.Alive);
            var asked = Questions(server, pair.Player!);
            Assert.That(asked, Has.Count.EqualTo(1), "Nobody asks whether they want it back.");
            asked[0].HandleMessage(new WolfmedChoiceMessage(true));
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(died), "They can't have it.");
        });
        await server.WaitPost(() => returns.After = System.TimeSpan.FromMinutes(10));
        await pair.CleanReturnAsync();
    }

    /// <summary>The questions somebody has open.</summary>
    internal static List<WolfmedChoiceEui> Questions(RobustIntegrationTest.ServerIntegrationInstance server, ICommonSession session)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var all = (IDictionary) typeof(EuiManager).GetField("_playerData", any)!.GetValue(server.ResolveDependency<EuiManager>())!;
        var theirs = all[session]!;
        return ((Dictionary<uint, BaseEui>) theirs.GetType().GetField("OpenUIs", any)!.GetValue(theirs)!).Values.OfType<WolfmedChoiceEui>().ToList();
    }

    /// <summary>What there is to see of somebody, but for the line that gives their age, and whether it is he or she.</summary>
    private static string[] Said(string text)
    {
        var lines = text.Replace("She ", "He ").Replace(" her ", " his ").Split('\n');
        return [lines[0], .. lines[2..]];
    }

    /// <summary>Whoever comes back as one of the Choir is a member from the first, under the name they had.</summary>
    [Test]
    public async Task AsOneOfTheChoir()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var returns = entMan.System<WGCathedralReturnedSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 4);
        var layer = entMan.GetComponent<WGCathedralLayerComponent>(ground);
        await server.WaitPost(() =>
        {
            // The song takes nobody with so few playing.
            server.CfgMan.SetCVar(WGChoirCVars.MinPlayers, 0);
            var died = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, layer.Centre + new Vector2(0.5f, -20.5f)));
            entMan.System<MetaDataSystem>().SetEntityName(died, "Test Subject");
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Subject");
            minds.TransferTo(mind, died);
            entMan.System<ChatSystem>().TrySendInGameICMessage(died, "It was me all along.", InGameICChatType.Speak, false, ignoreActionBlocker: true);
            entMan.System<MobStateSystem>().ChangeMobState(died, MobState.Dead);
            entMan.System<GhostSystem>().OnGhostAttempt(mind, canReturnGlobal: true, forced: true);
            returns.After = System.TimeSpan.Zero;
        });
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            var room = entMan.System<WGChoirSystem>().Room();
            var made = returns.TryReturn(pair.Player!, WGReturnAs.Choir);
            Assert.That(made, Is.Not.Null);
            Assert.That(entMan.HasComponent<WGChoirMemberComponent>(made!.Value), Is.True);

            // They have something to fight with under the robe, and are barefoot like the others.
            var worn = entMan.System<InventorySystem>();
            Assert.That(worn.TryGetSlotEntity(made.Value, "pocket1", out var gun) && entMan.HasComponent<GunComponent>(gun), Is.True, "They have no gun.");
            Assert.That(worn.TryGetSlotEntity(made.Value, "belt", out var belt), Is.True);
            Assert.That(entMan.GetComponent<StorageComponent>(belt!.Value).StoredItems, Has.Count.EqualTo(3));
            Assert.That(worn.TryGetSlotEntity(made.Value, "shoes", out _), Is.False);
            Assert.That(entMan.System<WGChoirSystem>().Room(), Is.EqualTo(room - 1));
            Assert.That(entMan.System<Content.Server._WG.Cathedral.Nave.WGCathedralPewSystem>().TryGet(out var nave), Is.True);
            var names = nave!.Value.Comp.Seats.Select(seat => entMan.GetComponent<Content.Server._WG.Cathedral.Nave.WGCathedralPewComponent>(seat).Sitter?.Name);
            Assert.That(names, Does.Contain("Test Subject"), "Their candle burns for somebody else.");
            Assert.That(entMan.System<WGCathedralSystem>().Joined.Select(voice => voice.Name), Has.No.Member("Test Subject"), "There is a recorder that knows who they were.");
        });
        await server.WaitPost(() => returns.After = System.TimeSpan.FromMinutes(10));
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever came back can walk in one of the lines without a key pressed, and keep a post that stands empty.</summary>
    [Test]
    public async Task TheyFallInAndTakeAPost()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var returns = entMan.System<WGCathedralReturnedSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var tables = entMan.System<WGTimetableSystem>();
        var chapels = entMan.System<WGCathedralChapelSystem>();
        var keepers = entMan.System<WGCathedralKeeperSystem>();
        var transform = entMan.System<SharedTransformSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 5);
        var layer = entMan.GetComponent<WGCathedralLayerComponent>(ground);
        await server.WaitPost(() =>
        {
            var died = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, layer.Centre + new Vector2(0.5f, -20.5f)));
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Subject");
            minds.TransferTo(mind, died);
            entMan.System<MobStateSystem>().ChangeMobState(died, MobState.Dead);
            entMan.System<GhostSystem>().OnGhostAttempt(mind, canReturnGlobal: true, forced: true);
            returns.After = System.TimeSpan.Zero;
        });
        await pair.RunTicksSync(10);

        var body = EntityUid.Invalid;
        var table = entMan.GetComponent<WGTimetableComponent>(ground);
        await server.WaitPost(() =>
        {
            body = returns.TryReturn(pair.Player!, WGReturnAs.Pilgrim)!.Value;
            returns.After = System.TimeSpan.FromMinutes(10);
            entMan.System<SharedBuckleSystem>().TryUnbuckle(body, body, popup: false);
        });

        // A line that walks for a good while yet, and nobody in it.
        var walks = -1;
        for (var waited = 0; waited < 60 && walks < 0; waited++)
        {
            await PlanetFixture.RunWorldSeconds(pair, 1f);
            await server.WaitPost(() => walks = Enumerable.Range(0, table.Table!.Beadles).FirstOrDefault(line => Enumerable.Range(0, 20)
                .All(second => tables.Where(table, line, timing.CurTime + System.TimeSpan.FromSeconds(second)).Doing == WGDoing.Walk), -1));
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(walks, Is.Not.Negative, "Nobody walks for long.");
            table.Gone[walks] = true;
            transform.SetCoordinates(body, new EntityCoordinates(ground, layer.Centre + tables.Where(table, walks, timing.CurTime).At));
            entMan.EventBus.RaiseLocalEvent(body, new WGFallInActionEvent());
            Assert.That(entMan.HasComponent<WGFallenInComponent>(body), Is.True, "They can't fall in.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 12f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<WGFallenInComponent>(body, out var fallen), Is.True, "They have lost their line.");
            var place = tables.Where(table, fallen!.Line, timing.CurTime, fallen.Behind).At;
            Assert.That((transform.GetWorldPosition(body) - layer.Centre - place).Length(), Is.LessThan(1.5f),
                $"They don't keep up: line {fallen.Line} is at {place}, they are at {transform.GetWorldPosition(body) - layer.Centre} and are walked {fallen.Way}.");
            var own = pair.Client.EntMan.GetEntity(entMan.GetNetEntity(body));
            var there = pair.Client.EntMan.System<SharedTransformSystem>().GetWorldPosition(own);
            Assert.That((there - transform.GetWorldPosition(body)).Length(), Is.LessThan(1.5f), "Their own screen has them somewhere else.");

            entMan.EventBus.RaiseLocalEvent(body, new WGFallInActionEvent());
            Assert.That(entMan.HasComponent<WGFallenInComponent>(body), Is.False, "They can't step out.");
        });

        // The ringer goes, and there is a post to be had.
        await server.WaitAssertion(() =>
        {
            Assert.That(chapels.TryGet(WGCathedralChapelKind.Belfry, out _, out var belfry), Is.True);
            var post = belfry!.Posts[0];
            transform.SetCoordinates(body, post.Round[0]);
            Assert.That(keepers.EmptyPost(body), Is.Null, "Somebody keeps it.");
            entMan.System<MobStateSystem>().ChangeMobState(post.Keeper!.Value, MobState.Dead);
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGCathedralReturnedComponent>(body).TakePost, Is.Not.Null, "They aren't offered it.");
            entMan.EventBus.RaiseLocalEvent(body, new WGTakePostActionEvent());
            Assert.That(keepers.Taker(WGCathedralChapelKind.Belfry), Is.EqualTo(body));
            Assert.That(chapels.Has(WGCathedralChapelKind.Belfry), Is.True, "Nobody keeps the bell.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitPost(() =>
        {
            Assert.That(keepers.Taker(WGCathedralChapelKind.Belfry), Is.EqualTo(body), "They lose it by standing there.");
            transform.SetCoordinates(body, new EntityCoordinates(ground, layer.Centre + new Vector2(0.5f, -20.5f)));
        });
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() => Assert.That(keepers.Taker(WGCathedralChapelKind.Belfry), Is.Null, "They keep it from the porch."));
        await pair.CleanReturnAsync();
    }

    private static async System.Threading.Tasks.Task UntilStroke(Content.IntegrationTests.Pair.TestPair pair)
    {
        var wait = 0.0;
        var timing = pair.Server.ResolveDependency<IGameTiming>();
        await pair.Server.WaitPost(() => wait = (WGCathedralBreath.Stroke + 1 - WGCathedralBreath.At(timing.CurTime) + WGCathedralBreath.Length) % WGCathedralBreath.Length);
        await PlanetFixture.RunWorldSeconds(pair, (float) wait);
    }
}
