#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.MentorHelp;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Light.Components;
using Content.Shared.Verbs;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Content.IntegrationTests.Tests._WG.MentorObserve;
using Content.Server._WG.Srom;
using Content.Shared._WG.Srom;
using Content.Shared.Bed.Sleep;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Srom;

/// <summary>Two live minds, a temporary room and no changes to the character profiles.</summary>
[TestFixture, TestOf(typeof(WGSromSystem))]
public sealed class WGSromTest
{
    /// <summary>Rebuild from disk after replacing the body. The same player's other profile stays independent.</summary>
    [Test]
    public async Task SanctuaryFollowsProfile()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var system = server.System<WGSromSystem>();
        var minds = server.System<SharedMindSystem>();
        var rate = (int) server.Timing.TickRate;
        var water = await MentorObserveTest.BreathableMap(pair);
        var (host, body) = await MentorObserveTest.Embodied(pair, "Keeper", water, "RMCMobSkrell");
        var dir = server.ResolveDependency<IResourceManager>().UserData;
        var file = new ResPath($"/srom/{host.UserId.UserId:N}-71.json");
        var second = new ResPath($"/srom/{host.UserId.UserId:N}-72.json");
        EntityUid oldMap = default;

        void Bind(int profile)
        {
            var owner = entities.EnsureComponent<WGSromOwnerComponent>(body);
            owner.User = host.UserId;
            owner.ProfileId = profile;
        }

        void Leave()
        {
            var wake = new WGSromWakeEvent();
            entities.EventBus.RaiseLocalEvent(host.AttachedEntity!.Value, wake);
            Assert.That(wake.Handled);
        }

        void Check(string sea, WGSromForm shape, bool created)
        {
            var avatar = host.AttachedEntity!.Value;
            var at = entities.GetComponent<TransformComponent>(avatar);
            var grid = at.GridUid!.Value;
            var tile = server.System<SharedMapSystem>().GetTileRef(grid,
                entities.GetComponent<MapGridComponent>(grid), Vector2i.Zero);
            Assert.That(tile.Tile.TypeId, Is.EqualTo(server.ResolveDependency<ITileDefinitionManager>()[sea].TileId));
            Assert.That(server.System<SharedAppearanceSystem>().TryGetData<WGSromForm>(
                avatar, WGSromVisual.Form, out var form) && form == shape);
            var planted = false;
            var initial = false;
            var query = entities.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var transform))
            {
                if (transform.GridUid != grid)
                    continue;
                planted |= meta.EntityPrototype?.ID == "WGSromLantern" && transform.Coordinates.Equals(new EntityCoordinates(grid, 1.5f, 1.5f));
                initial |= meta.EntityPrototype?.ID == "WGSromLotus" && transform.Coordinates.Equals(new EntityCoordinates(grid, -2.5f, 1.5f));
            }
            Assert.That(planted, Is.EqualTo(created));
            Assert.That(initial, Is.EqualTo(!created));
        }

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGSromCVars.Enabled, true);
            Bind(71);
            Assert.That(system.Begin(body));
        });
        await pair.RunTicksSync(rate * 5);
        await server.WaitAssertion(() =>
        {
            var avatar = host.AttachedEntity!.Value;
            var at = entities.GetComponent<TransformComponent>(avatar);
            oldMap = at.MapUid!.Value;
            entities.EventBus.RaiseLocalEvent(avatar, new WGSromShapeEvent
            {
                Target = new EntityCoordinates(at.GridUid!.Value, -2.5f, 1.5f),
                Brush = WGSromBrush.Erase,
            });
            entities.EventBus.RaiseLocalEvent(avatar, new WGSromShapeEvent
            {
                Target = new EntityCoordinates(at.GridUid.Value, 1.5f, 1.5f),
                Brush = WGSromBrush.Lantern,
            });
            entities.EventBus.RaiseLocalEvent(avatar, new WGSromTideEvent());
            entities.EventBus.RaiseLocalEvent(avatar, new WGSromChangeEvent());
            Assert.That(dir.Exists(file), "The last edit must be durable even before the dream ends.");
            Leave();
        });
        await pair.RunTicksSync(rate);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.EntityExists(oldMap), Is.False);
            Assert.That(minds.TryGetMind(body, out var mind, out _));
            var next = entities.Spawn("RMCMobSkrell", new MapCoordinates(1, 0, water));
            minds.TransferTo(mind, next);
            body = next;
            Bind(72);
            Assert.That(system.Begin(body));
        });
        await pair.RunTicksSync(rate * 5);
        await server.WaitAssertion(() =>
        {
            Check("WGSromLagoon", WGSromForm.Ray, false);
            Assert.That(dir.Exists(second), Is.False);
            Leave();
        });
        await pair.RunTicksSync(rate);
        await server.WaitAssertion(() =>
        {
            Bind(71);
            Assert.That(system.Begin(body));
        });
        await pair.RunTicksSync(rate * 5);
        await server.WaitAssertion(() =>
        {
            Check("WGSromDusk", WGSromForm.Bell, true);
            Leave();
        });
        await pair.RunTicksSync(rate);
        await server.WaitAssertion(() =>
        {
            dir.Delete(file);
            server.CfgMan.SetCVar(WGSromCVars.Enabled, false);
        });
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PrivatePool()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var system = server.System<WGSromSystem>();
        var minds = server.System<SharedMindSystem>();
        var sleep = server.System<SleepingSystem>();
        var rate = (int) server.Timing.TickRate;
        var water = await MentorObserveTest.BreathableMap(pair);
        var (host, a) = await MentorObserveTest.Embodied(pair, "Dreamer", water, "RMCMobSkrell");
        var (guest, b) = await MentorObserveTest.Embodied(pair, "Visitor", water, "WGMobMoyo");
        EntityUid ray = default, jelly = default, dream = default;
        void Choose(EntityUid user, EntityUid target, string key) =>
            server.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(Verb))
                .Single(v => v.Text == Loc.GetString(key)).Act!.Invoke();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGSromCVars.Enabled, true);
            Assert.That(system.Begin(b), Is.False);
            Assert.That(system.Accept(a, b), Is.False);
            Choose(a, b, "wg-srom-offer");
            Assert.That(entities.HasComponent<SleepingComponent>(b), Is.False);
            Assert.That(system.Accept(a, a), Is.False);
            Choose(b, a, "wg-srom-accept");
            Assert.That(system.Accept(a, b), Is.False);
            Assert.That(entities.HasComponent<SleepingComponent>(a), Is.True);
            Assert.That(entities.HasComponent<SleepingComponent>(b), Is.True);
            Assert.That(host.AttachedEntity, Is.EqualTo(a));
        });

        await pair.RunTicksSync(5 * rate);
        await server.WaitAssertion(() =>
        {
            ray = host.AttachedEntity!.Value;
            jelly = guest.AttachedEntity!.Value;
            Assert.That(entities.HasComponent<WGSromAvatarComponent>(ray), Is.True);
            Assert.That(entities.HasComponent<WGSromAvatarComponent>(jelly), Is.True);
            Assert.That(minds.TryGetMind(a, out _, out var owner) && owner.VisitingEntity == ray && owner.OwnedEntity == a);
            var at = entities.GetComponent<TransformComponent>(ray);
            dream = at.MapUid!.Value;
            Assert.That(at.MapID, Is.Not.EqualTo(water));
            Assert.That(entities.GetComponent<TransformComponent>(jelly).MapUid, Is.EqualTo(dream));
            Assert.That(entities.GetComponent<TransformComponent>(a).MapID, Is.EqualTo(water));
            Assert.That(entities.HasComponent<ImplicitRoofComponent>(at.GridUid!.Value), Is.False);
            var point = new EntityCoordinates(at.GridUid!.Value, 1.5f, 1.5f);
            var escape = new WGSromShapeEvent { Target = entities.GetComponent<TransformComponent>(a).Coordinates };
            entities.EventBus.RaiseLocalEvent(ray, escape);
            Assert.That(escape.Handled, Is.False);
            var plant = new WGSromShapeEvent { Target = point, Brush = WGSromBrush.Lotus };
            entities.EventBus.RaiseLocalEvent(jelly, plant);
            Assert.That(plant.Handled, Is.False);
            entities.EventBus.RaiseLocalEvent(ray, plant);
            Assert.That(plant.Handled);
            var erase = new WGSromShapeEvent { Target = point, Brush = WGSromBrush.Erase };
            entities.EventBus.RaiseLocalEvent(ray, erase);
            Assert.That(erase.Handled);
            var tide = new WGSromTideEvent();
            entities.EventBus.RaiseLocalEvent(ray, tide);
            Assert.That(tide.Handled);
            var change = new WGSromChangeEvent();
            entities.EventBus.RaiseLocalEvent(jelly, change);
            Assert.That(change.Handled);
            Assert.That(server.System<SharedAppearanceSystem>().TryGetData<WGSromForm>(
                jelly, WGSromVisual.Form, out var form) && form == WGSromForm.Moth);
            Assert.That(sleep.TryWaking(b), Is.True);
        });

        await pair.RunTicksSync(rate);
        await server.WaitAssertion(() =>
        {
            Assert.That(host.AttachedEntity, Is.EqualTo(a));
            Assert.That(guest.AttachedEntity, Is.EqualTo(b));
            Assert.That(entities.EntityExists(ray) || entities.EntityExists(jelly) || entities.EntityExists(dream), Is.False);
            Assert.That(entities.HasComponent<SleepingComponent>(a), Is.False);
            Assert.That(entities.GetComponent<HumanoidAppearanceComponent>(b).Species.Id, Is.EqualTo("WGMoyo"));
            Assert.That(system.Begin(a), Is.True);
        });
        await pair.RunTicksSync(rate * 5);
        await server.WaitAssertion(() =>
        {
            var wake = new WGSromWakeEvent();
            entities.EventBus.RaiseLocalEvent(host.AttachedEntity!.Value, wake);
            Assert.That(wake.Handled);
        });
        await pair.RunTicksSync(rate);
        await server.WaitAssertion(() =>
        {
            Assert.That(host.AttachedEntity, Is.EqualTo(a));
            Choose(a, a, "wg-srom-alone");
        });
        await pair.RunTicksSync(5 * rate);
        await server.WaitAssertion(() =>
        {
            Assert.That(host.AttachedEntity, Is.Not.EqualTo(a));
            var damage = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 5);
            server.System<DamageableSystem>().TryChangeDamage(a, damage, true);
        });
        await pair.RunTicksSync(rate);
        await server.WaitAssertion(() =>
        {
            Assert.That(host.AttachedEntity, Is.EqualTo(a));
            Assert.That(system.Invite(a, b) && system.Accept(a, b));
            server.System<SharedTransformSystem>().SetWorldPosition(b, new System.Numerics.Vector2(8, 0));
        });
        await pair.RunTicksSync(rate);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<SleepingComponent>(a) || entities.HasComponent<SleepingComponent>(b), Is.False);
            Assert.That(host.AttachedEntity, Is.EqualTo(a));
            Assert.That(guest.AttachedEntity, Is.EqualTo(b));
            server.CfgMan.SetCVar(WGSromCVars.Enabled, false);
            Assert.That(system.Begin(a), Is.False);
        });
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }
}
