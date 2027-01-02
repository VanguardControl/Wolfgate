#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Popups;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._WG.WithinReach;
using Content.Shared.CCVar;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.UnitTesting;
using ClientReach = Content.Client._WG.WithinReach.WGWithinReachSystem;
using ServerReach = Content.Server._WG.WithinReach.WGWithinReachSystem;

namespace Content.IntegrationTests.Tests._WG.WithinReach;

/// <summary>A player with one hand and an inventory on a strip of floor, and what the Within Reach tests do with them.</summary>
public abstract class WGReachTestBase : InteractionTest
{
    protected const string Item = "WGReachTestItem";
    protected const string Bag = "WGReachTestBag";

    /// <summary>How many of <see cref="Item"/> go into <see cref="Bag"/>.</summary>
    protected const int BagSize = 16;

    protected override string PlayerPrototype => "WGReachTestMob";

    protected ServerReach SReach => Server.System<ServerReach>();
    protected ClientReach CReach => Client.System<ClientReach>();

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGReachTestMob
  components:
  - type: Body
    prototype: Aghost
  - type: DoAfter
  - type: Hands
  - type: ComplexInteraction
  - type: MindContainer
  - type: Stripping
  - type: Puller
  - type: Physics
  - type: GravityAffected
  - type: UserInterface
  - type: Examiner
  - type: Sprite
    sprite: Objects/Specific/Chemistry/syringe.rsi
    state: syringe_base0
  - type: Inventory
  - type: InventorySlots
  - type: ContainerContainer

- type: entity
  id: WGReachTestItem
  parent: BaseItem
  name: reach test item
  components:
  - type: Sprite
    sprite: Objects/Specific/Chemistry/syringe.rsi
    state: syringe_base0
  - type: Item
    size: Tiny

- type: entity
  id: WGReachTestBag
  parent: BaseStorageItem
  name: reach test bag
  components:
  - type: Sprite
    sprite: Objects/Specific/Chemistry/syringe.rsi
    state: syringe_base0
  - type: Item
    size: Large
  - type: Clothing
    slots: [back]
  - type: Storage
    maxItemSize: Normal
    grid:
    - 0,0,3,3

- type: entity
  id: WGReachTestLockedBag
  parent: WGReachTestBag
  components:
  - type: Lock

# The same to look at, with other things in them.
- type: entity
  id: WGReachTestFlask
  parent: WGReachTestItem
  name: reach test flask
  components:
  - type: SolutionContainerManager
    solutions:
      drink:
        maxVol: 10
        reagents:
        - ReagentId: Water
          Quantity: 10

- type: entity
  id: WGReachTestFlaskPoisoned
  parent: WGReachTestFlask
  components:
  - type: SolutionContainerManager
    solutions:
      drink:
        maxVol: 10
        reagents:
        - ReagentId: Water
          Quantity: 5
        - ReagentId: Toxin
          Quantity: 5
";

    [SetUp]
    public override async Task Setup()
    {
        await base.Setup();
        for (var x = -2; x <= 3; x++)
        {
            await SetTile(Plating, SEntMan.GetNetCoordinates(At(x)), MapData.Grid);
        }

        await AddGravity();
        await RunTicks(5);
    }

    /// <summary>Runs both sides until something is so on one of them, and fails if it never is.</summary>
    protected async Task WaitFor(RobustIntegrationTest.IntegrationInstance side, Func<bool> condition, string what)
    {
        var met = false;
        for (var tick = 0; tick < 600 && !met; tick++)
        {
            await RunTicks(1);
            await side.WaitPost(() => met = condition());
        }

        Assert.That(met, $"Waited in vain for {what}.");
    }

    /// <summary>Waits until the client can tell the kinds of items.</summary>
    protected async Task LearnKinds()
    {
        var kinds = Client.System<Content.Client._WG.WithinReach.WGItemKindSystem>();
        await Client.WaitPost(() => kinds.Ask());
        await WaitFor(Client, () => kinds.Known, "the client to know the kinds");
    }

    /// <summary>A point beside the player, in tiles.</summary>
    protected EntityCoordinates At(float x, float y = 0f)
    {
        return SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(x, y));
    }

    protected async Task<EntityUid> Spawn(string prototype, float x, float y = 0f)
    {
        return await SpawnEntity(prototype, At(x, y));
    }

    protected async Task<List<EntityUid>> SpawnMany(string prototype, int count, float x)
    {
        var made = new List<EntityUid>();
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < count; i++)
            {
                made.Add(SEntMan.SpawnAtPosition(prototype, At(x + i % 5 * 0.04f, i % 7 * 0.04f)));
            }
        });
        await RunTicks(10);
        return made;
    }

    protected async Task<EntityUid> Wear(string prototype, string slot, EntityUid? wearer = null)
    {
        var item = await Spawn(prototype, 0f);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<InventorySystem>().TryEquip(wearer ?? SPlayer, item, slot, silent: true, force: true), $"{prototype} in {slot}"));
        await RunTicks(5);
        return item;
    }

    /// <summary>Puts an item into a storage, whatever keeps a player from it.</summary>
    protected async Task Stow(EntityUid item, EntityUid storage)
    {
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<SharedContainerSystem>().Insert(item, SEntMan.GetComponent<StorageComponent>(storage).Container)));
        await RunTicks(5);
    }

    protected int Stored(EntityUid storage) => SEntMan.GetComponent<StorageComponent>(storage).Container.ContainedEntities.Count;

    /// <summary>Sends what the window would, for things on the server.</summary>
    protected async Task Ask(WGReachAction action, IEnumerable<EntityUid> items, EntityUid? target = null, EntityCoordinates? at = null)
    {
        var message = new WGReachRequestEvent(action, items.Select(uid => SEntMan.GetNetEntity(uid)).ToList(), SEntMan.GetNetEntity(target),
            at: SEntMan.GetNetCoordinates(at));
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(message));
        await RunTicks(10);
    }

    /// <summary>Turns on the rate limit for interactions as a server has it. The pool switches it off.</summary>
    protected async Task LimitRate()
    {
        var config = Server.ResolveDependency<IConfigurationManager>();
        await Server.WaitPost(() =>
        {
            config.SetCVar(CCVars.InteractionRateLimitCount, CCVars.InteractionRateLimitCount.DefaultValue);
            config.SetCVar(CCVars.InteractionRateLimitPeriod, CCVars.InteractionRateLimitPeriod.DefaultValue);
        });

        // The pool's own short period has to be over, or its count goes on.
        await RunTicks(5);
    }

    /// <summary>Waits until the player is told something.</summary>
    protected async Task WaitForPopup(string id)
    {
        var popups = Client.System<PopupSystem>();
        await WaitFor(Client, () => popups.WorldLabels.Any(label => label.Text == Loc.GetString(id)), $"the popup {id}");
    }
}
