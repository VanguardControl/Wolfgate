#nullable enable
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceDiona;
using Content.Server.Hands.Systems;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>A plucked nymph fetches, clings and comes home, takes no more than it may, and is only ever in one place.</summary>
[TestFixture]
[TestOf(typeof(WGThrownNymphSystem))]
public sealed class ThrowNymphTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobDiona
  id: WGTestDionaThrower
  components:
  - type: WGNymphThrower
    pluckTime: 0.2
    trickWait: 0
    clingTime: 2
";

    [Test]
    public async Task FetchesAndComesHome()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (diona, held, nymph) = await Pluck(pair);
        EntityUid pen = default;
        EntityCoordinates home = default;

        await server.WaitAssertion(() =>
        {
            home = entMan.GetComponent<TransformComponent>(diona).Coordinates;
            Assert.That(entMan.GetComponent<WGNymphSenderComponent>(diona).Out, Is.EqualTo(nymph), "its stomach is still in there");
            Assert.That(entMan.System<WGThrownNymphSystem>().TryPluck(diona, WGNymphPart.Lungs), Is.False, "plucked a second");

            var there = new EntityCoordinates(home.EntityId, home.X, home.Y + 3f);
            pen = entMan.SpawnAttachedTo("Pen", there);
            Assert.That(entMan.System<HandsSystem>().ThrowHeldItem(diona, there), Is.True);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(held), Is.True, "the thrown thing is still there");
            // It may be home by now. If not, the walk is the pathfinder's business.
            if (!entMan.Deleted(nymph))
                entMan.System<SharedTransformSystem>().SetCoordinates(nymph, new EntityCoordinates(home.EntityId, home.X, home.Y + 0.8f));
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(nymph), Is.True, "didn't climb back in");
            Assert.That(entMan.GetComponent<WGNymphSenderComponent>(diona).Out, Is.Null);
            Assert.That(entMan.Deleted(pen), Is.False);
            Assert.That(entMan.System<HandsSystem>().IsHolding(diona.Owner, pen), Is.True, "didn't hand it over");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TakesAHatAndNoHelmet()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (diona, held, nymph) = await Pluck(pair);

        await server.WaitAssertion(() =>
        {
            var thrown = entMan.System<WGThrownNymphSystem>();
            var inventory = entMan.System<InventorySystem>();
            var spot = entMan.GetComponent<TransformComponent>(diona).Coordinates;
            Assert.That(entMan.System<SharedContainerSystem>().TryRemoveFromContainer(nymph), Is.True);
            entMan.System<SharedTransformSystem>().SetCoordinates(nymph, spot);

            var human = entMan.SpawnAttachedTo("MobHuman", spot);
            var helmet = entMan.SpawnAttachedTo("ClothingHeadHelmetBasic", spot);
            Assert.That(inventory.TryEquip(human, helmet, "head", silent: true, force: true), Is.True);
            Assert.That(thrown.TryTakeHat(nymph, human, diona), Is.False, "took a helmet");
            Assert.That(inventory.TryGetSlotEntity(human, "head", out var worn) && worn == helmet, Is.True);

            Assert.That(inventory.TryUnequip(human, "head", silent: true, force: true), Is.True);
            var hat = entMan.SpawnAttachedTo("ClothingHeadHatTophat", spot);
            Assert.That(inventory.TryEquip(human, hat, "head", silent: true, force: true), Is.True);
            Assert.That(thrown.TryTakeHat(nymph, human, diona), Is.True);
            Assert.That(inventory.TryGetSlotEntity(human, "head", out _), Is.False);
            Assert.That(entMan.GetComponent<WGNymphLoadComponent>(nymph).Item?.Id, Is.EqualTo("ClothingHeadHatTophat"), "nobody can see the hat");

            Assert.That(thrown.IsSoftHat(entMan.SpawnAttachedTo("ClothingHeadHatWelding", spot), "Normal"), Is.False);
            entMan.DeleteEntity(held);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ClingsUntilPulledOffOrTired()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var thrown = entMan.System<WGThrownNymphSystem>();
        var (diona, _, nymph) = await Pluck(pair);
        EntityUid human = default;
        EntityUid other = default;
        var speed = 0f;

        await server.WaitAssertion(() =>
        {
            var spot = entMan.GetComponent<TransformComponent>(diona).Coordinates;
            human = entMan.SpawnAttachedTo("MobHuman", spot);
            other = entMan.SpawnAttachedTo("MobHuman", spot);
            DionaTestKit.Protect(entMan, human);
            DionaTestKit.Protect(entMan, other);
            speed = entMan.GetComponent<MovementSpeedModifierComponent>(human).CurrentSprintSpeed;
            Assert.That(thrown.TryCling(nymph, human, diona), Is.True);
            Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(human).CurrentSprintSpeed, Is.EqualTo(speed * 0.75f).Within(0.01f));
            Assert.That(thrown.TryPullOff(other, (human, entMan.GetComponent<WGClungToComponent>(human))), Is.True);
        });
        await pair.RunSeconds(1.3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGClungToComponent>(human), Is.False, "still on the leg");
            Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(human).CurrentSprintSpeed, Is.EqualTo(speed).Within(0.01f));
            var caught = entMan.System<HandsSystem>().EnumerateHeld(other).Where(item => entMan.HasComponent<WGHeldNymphComponent>(item)).ToList();
            Assert.That(caught, Has.Count.EqualTo(1), "whoever pulled it off has no nymph");
            Assert.That(entMan.GetComponent<WGHeldNymphComponent>(caught[0]).Nymph, Is.EqualTo(nymph));

            // Not the same person again, but someone else is fair game.
            Assert.That(thrown.TryCling(nymph, human, diona), Is.False);
            Assert.That(thrown.TryCling(nymph, other, diona), Is.True);
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGClungToComponent>(other), Is.False, "it never tires");
            Assert.That(entMan.Deleted(other), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever makes an end of a nymph in a bag costs its Diona a stomach.</summary>
    [Test]
    public async Task LosingItInAHandCostsTheSame()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (diona, held, nymph) = await Pluck(pair);

        await server.WaitPost(() => entMan.DeleteEntity(held));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(nymph), Is.True);
            Assert.That(entMan.HasComponent<StunnedComponent>(diona), Is.True);
            Assert.That(entMan.GetComponent<WGNymphSenderComponent>(diona).Regrowing.Keys, Is.EquivalentTo(new[] { WGNymphPart.Stomach }));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A Diona with its stomach in its hand.</summary>
    private static async Task<(Entity<WGNymphThrowerComponent> Diona, EntityUid Held, EntityUid Nymph)> Pluck(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        Entity<WGNymphThrowerComponent> diona = default;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            var gravity = entMan.EnsureComponent<GravityComponent>(map.Grid);
            gravity.Enabled = true;
            gravity.Inherent = true;
            entMan.Dirty(map.Grid.Owner, gravity);

            var body = entMan.SpawnAttachedTo("WGTestDionaThrower", DionaTestKit.At(map.Grid, 3, 1));
            DionaTestKit.Protect(entMan, body);
            entMan.System<SharedGravitySystem>().RefreshWeightless(body);
            diona = (body, entMan.GetComponent<WGNymphThrowerComponent>(body));
            Assert.That(entMan.System<WGThrownNymphSystem>().TryPluck(diona, WGNymphPart.Stomach), Is.True);
        });
        await pair.RunSeconds(0.5f);

        EntityUid held = default;
        EntityUid nymph = default;
        await server.WaitAssertion(() =>
        {
            var items = entMan.System<HandsSystem>().EnumerateHeld(diona).Where(item => entMan.HasComponent<WGHeldNymphComponent>(item)).ToList();
            Assert.That(items, Has.Count.EqualTo(1), "no nymph in its hand");
            held = items[0];
            nymph = entMan.GetComponent<WGHeldNymphComponent>(held).Nymph;
            DionaTestKit.Protect(entMan, nymph);
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(nymph), Is.True);
        });
        return (diona, held, nymph);
    }
}