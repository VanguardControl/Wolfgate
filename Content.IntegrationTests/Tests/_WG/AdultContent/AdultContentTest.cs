#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.AdultContent;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server.Body.Systems;
using Content.Server.Power.Components;
using Content.Shared._WG.AdultContent;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.UserInterface;
using Content.Shared.VendingMachines;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;

namespace Content.IntegrationTests.Tests._WG.AdultContent;

/// <summary>
/// Adult items, their machine, drugs and drinks are plain and do nothing for a player with Adult content off, and what they
/// are reaches only a player with it on.
/// </summary>
[TestFixture]
[TestOf(typeof(SharedWGAdultContentSystem))]
public sealed class AdultContentTest
{
    private const string Item = "WhipPink";
    private const string Machine = "WGVendingMachineAdult";
    private const string Mask = "WGMeridianClothingMaskMuzzleBallgag";
    private const string Drink = "RandyStallion";
    private const string Blood = "chemicals";

    private static readonly ProtoId<WGDrugProfilePrototype> Drug = "WGPomelustine";

    /// <summary>Ticks for a state change to reach the client and its next frame.</summary>
    private const int SyncTicks = 10;

    /// <summary>The look isn't sent with the switch off, is sent once it is on, and isn't shown once it is off again.</summary>
    [Test]
    public async Task LookReachesOnlyAdultViewers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var sEntMan = server.EntMan;
        var cEntMan = pair.Client.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);

        EntityUid item = default;
        EntityUid machine = default;
        await server.WaitPost(() =>
        {
            item = sEntMan.SpawnAttachedTo(Item, player.Map.GridCoords);
            machine = sEntMan.SpawnAttachedTo(Machine, player.Map.GridCoords);
        });
        await pair.RunTicksSync(SyncTicks);

        await AssertPlain("before the switch is on");
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(ClientContent(item)?.Look, Is.Null, "The item's look was sent to a player with Adult content off.");
            Assert.That(ClientContent(machine)?.Look, Is.Null, "The machine's look was sent to a player with Adult content off.");
            Assert.That(ClientContent(machine)?.Stock ?? new(), Is.Empty, "The machine's stock was sent to a player with Adult content off.");
        });

        await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle);
        await GenitalConsentTestHelpers.WaitFor(pair, () => ClientContent(item)?.Look != null, "the client to receive the item's look");
        await pair.RunTicksSync(SyncTicks);

        await pair.Client.WaitAssertion(() =>
        {
            var uid = pair.ToClientUid(item);
            var viewer = pair.ToClientUid(player.Body);
            var real = Loc.GetString($"wg-adult-item-{Item}");
            Assert.Multiple(() =>
            {
                Assert.That(Identity.Name(uid, cEntMan, viewer), Is.EqualTo(real));
                Assert.That(Identity.Name(uid, cEntMan), Is.Not.EqualTo(real), "Without a viewer the name stays plain.");
                Assert.That(ClientContent(item)!.Shown, Is.True);
                Assert.That(ClientContent(item)!.AddedLayers, Is.GreaterThan(0));
                Assert.That(ClientContent(machine)!.Stock, Does.ContainKey(Item));
                Assert.That(pair.Client.ProtoMan.Index<ReagentPrototype>(Drink).LocalizedName, Is.EqualTo(Loc.GetString("wg-adult-drink-randystallion")));
            });
        });
        await server.WaitAssertion(() =>
        {
            var text = sEntMan.System<ExamineSystemShared>().GetExamineText(item, player.Body).ToString();
            Assert.That(text, Does.Contain(Loc.GetString($"wg-adult-item-{Item}.desc")));
        });

        await GenitalConsentTestHelpers.SetPlayerConsent(pair);
        await pair.RunTicksSync(SyncTicks);
        await AssertPlain("once the switch is off again");

        await pair.CleanReturnAsync();
        return;

        WGAdultContentComponent? ClientContent(EntityUid uid)
        {
            return cEntMan.GetComponentOrNull<WGAdultContentComponent>(pair.ToClientUid(uid));
        }

        async Task AssertPlain(string when)
        {
            await pair.Client.WaitAssertion(() =>
            {
                var uid = pair.ToClientUid(item);
                var viewer = pair.ToClientUid(player.Body);
                var sprite = cEntMan.GetComponent<SpriteComponent>(uid);
                Assert.Multiple(() =>
                {
                    Assert.That(cEntMan.System<WGAdultContentClientSystem>().Showing, Is.False, when);
                    Assert.That(Identity.Name(uid, cEntMan, viewer), Is.EqualTo(Loc.GetString("ent-WGAdultItemBase")), when);
                    Assert.That(Identity.Name(pair.ToClientUid(machine), cEntMan, viewer), Is.EqualTo(Loc.GetString($"ent-{Machine}")), when);
                    Assert.That(sprite.AllLayers.Count(layer => layer.Visible), Is.EqualTo(1), $"Only the plain layer is drawn {when}.");
                    Assert.That(pair.Client.ProtoMan.Index<ReagentPrototype>(Drink).LocalizedName, Is.EqualTo(Loc.GetString("wg-adult-content-plain-drink")), when);
                });
            });
            await server.WaitAssertion(() =>
            {
                var text = sEntMan.System<ExamineSystemShared>().GetExamineText(item, player.Body).ToString();
                Assert.That(text, Does.Contain(Loc.GetString("ent-WGAdultItemBase.desc")), when);
                Assert.That(text, Does.Not.Contain(Loc.GetString($"wg-adult-item-{Item}.desc")), when);
            });
        }
    }

    /// <summary>The machine refuses a player with the switch off, and sells no drug to anyone.</summary>
    [Test]
    public async Task MachineOpensOnlyWithAdultContentOn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var machine = entMan.SpawnAttachedTo(Machine, map.GridCoords);
            entMan.GetComponent<ApcPowerReceiverComponent>(machine).NeedsPower = false;
            entMan.GetComponent<ApcPowerReceiverComponent>(machine).Powered = true;
            var user = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, map.GridCoords);

            bool Opens()
            {
                var ev = new ActivatableUIOpenAttemptEvent(user);
                entMan.EventBus.RaiseLocalEvent(machine, ev);
                return !ev.Cancelled;
            }

            RevokeConsent(entMan, user);
            Assert.That(Opens(), Is.False, "It opened with Adult content off.");
            GrantConsent(entMan, user);
            Assert.That(Opens(), Is.True, "It stayed shut with Adult content on.");

            var pack = server.ProtoMan.Index<VendingMachineInventoryPrototype>(entMan.GetComponent<VendingMachineComponent>(machine).PackPrototypeId);
            foreach (var id in pack.StartingInventory.Keys)
            {
                var item = server.ProtoMan.Index<EntityPrototype>(id);
                Assert.That(item.HasComp<SolutionContainerManagerComponent>(entMan.ComponentFactory), Is.False, $"{id} could hold a drug.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An adult drug gives no level, dependence or slowdown with the switch off, and stops when it is turned off.</summary>
    [Test]
    public async Task DrugDoesNothingWithAdultContentOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var intoxication = server.System<WGIntoxicationSystem>();
            var dependence = server.System<WGDependenceSystem>();
            var bloodstream = server.System<BloodstreamSystem>();

            EntityUid Drugged(bool agrees)
            {
                var mob = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, map.GridCoords);
                if (agrees)
                    GrantConsent(entMan, mob);
                else
                    RevokeConsent(entMan, mob);

                Assert.That(bloodstream.TryAddToChemicals(mob, new Solution("Pomelustine", 15)), Is.True);
                intoxication.RegisterDose(mob, Drug, 5f);
                intoxication.AddLevel(mob, Drug, 5f);
                entMan.AddComponent<WGDependentAphrodisiacComponent>(mob);
                intoxication.Tick(1f);
                return mob;
            }

            var off = Drugged(false);
            Assert.Multiple(() =>
            {
                Assert.That(intoxication.GetLevel(off, Drug), Is.Zero, "The drug worked with Adult content off.");
                Assert.That(entMan.HasComponent<WGDependenceComponent>(off), Is.False, "The drug or the trait made a habit with Adult content off.");
            });

            var on = Drugged(true);
            Assert.Multiple(() =>
            {
                Assert.That(intoxication.GetLevel(on, Drug), Is.GreaterThan(0f), "The drug did nothing with Adult content on.");
                Assert.That(entMan.GetComponent<WGDependenceComponent>(on).Meter, Does.ContainKey(WGDrugFamily.Aphrodisiac));
            });

            // Disconnected counts as not agreeing.
            GenitalConsentTestHelpers.SetSsd(entMan, on, true);
            intoxication.Tick(1f);
            Assert.That(intoxication.GetLevel(on, Drug), Is.Zero, "The drug works on a disconnected player.");

            GenitalConsentTestHelpers.SetSsd(entMan, on, false);
            intoxication.RegisterDose(on, Drug, 1f);
            intoxication.Tick(1f);
            Assert.That(intoxication.GetLevel(on, Drug), Is.GreaterThan(0f), "The drug in the blood works again once the player is back.");

            RevokeConsent(entMan, on);
            intoxication.Tick(1f);
            dependence.Tick(1f);
            Assert.Multiple(() =>
            {
                Assert.That(intoxication.GetLevel(on, Drug), Is.Zero, "The high outlasted the switch.");
                Assert.That(!entMan.TryGetComponent<WGIntoxicationComponent>(on, out var high) || high.Crashes.Count == 0, Is.True, "It ended in a crash.");
                Assert.That(!entMan.TryGetComponent<WGDependenceComponent>(on, out var habit) || !habit.Meter.ContainsKey(WGDrugFamily.Aphrodisiac), Is.True, "The habit outlasted the switch.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A drunk adult drink puts nothing into the blood of someone with the switch off, and its drug and alcohol into that of someone with it on.</summary>
    [Test]
    public async Task DrinkDoesNothingWithAdultContentOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid off = default;
        EntityUid on = default;
        await server.WaitAssertion(() =>
        {
            // The stomach passes a drink on to the blood, where its organ metabolises it.
            var bloodstream = server.System<BloodstreamSystem>();

            EntityUid Drinker()
            {
                var mob = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, map.GridCoords);
                Assert.That(bloodstream.TryAddToChemicals(mob, new Solution(Drink, 20)), Is.True);
                return mob;
            }

            off = Drinker();
            on = Drinker();
            RevokeConsent(entMan, off);
            GrantConsent(entMan, on);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            var solutions = server.System<SharedSolutionContainerSystem>();

            float InBlood(EntityUid mob, string reagent)
            {
                Assert.That(solutions.TryGetSolution(mob, Blood, out _, out var solution), Is.True);
                return solution!.GetTotalPrototypeQuantity(reagent).Float();
            }

            Assert.Multiple(() =>
            {
                Assert.That(InBlood(off, Drink), Is.LessThan(20f), "Precondition: the drink was metabolised.");
                Assert.That(InBlood(off, "Pomelustine"), Is.Zero, "The drink's drug reached someone with Adult content off.");
                Assert.That(InBlood(off, "Ethanol"), Is.Zero, "The drink's alcohol reached someone with Adult content off.");
                Assert.That(InBlood(on, "Pomelustine"), Is.GreaterThan(0f), "The drink did nothing with Adult content on.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An adult mask goes only on someone with the switch on, and comes off when it is turned off.</summary>
    [Test]
    public async Task MaskFollowsTheWearersSwitch()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var inventory = server.System<InventorySystem>();
            var mob = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, map.GridCoords);
            var mask = entMan.SpawnAttachedTo(Mask, map.GridCoords);

            RevokeConsent(entMan, mob);
            Assert.That(inventory.CanEquip(mob, mask, "mask", out _), Is.False, "It went on someone with Adult content off.");

            GrantConsent(entMan, mob);
            Assert.That(inventory.TryEquip(mob, mask, "mask"), Is.True, "It doesn't go on someone with Adult content on.");

            RevokeConsent(entMan, mob);
            Assert.That(inventory.TryGetSlotEntity(mob, "mask", out _), Is.False, "It stayed on after the switch was turned off.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Everything adult is marked as such, so the gate covers it: the server only ever reads the plain name, and every drug
    /// that doses an adult profile, and every drink that makes one, is itself adult.
    /// </summary>
    [Test]
    public async Task EverythingAdultIsMarked()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var factory = server.EntMan.ComponentFactory;

        await server.WaitAssertion(() =>
        {
            var intoxication = server.System<WGIntoxicationSystem>();
            Assert.Multiple(() =>
            {
                foreach (var profile in server.ProtoMan.EnumeratePrototypes<WGDrugProfilePrototype>())
                {
                    Assert.That(profile.Adult, Is.EqualTo(profile.Family == WGDrugFamily.Aphrodisiac), profile.ID);
                }

                var adult = new HashSet<string>();
                foreach (var reagent in server.ProtoMan.EnumeratePrototypes<ReagentPrototype>())
                {
                    if (intoxication.Doses(reagent.ID).Any(dose => server.ProtoMan.Index(dose.Profile).Adult))
                        Assert.That(reagent.WgAdult, Is.Not.Null, $"{reagent.ID} doses an adult drug.");

                    if (reagent.WgAdult is not { } real)
                        continue;

                    adult.Add(reagent.ID);
                    Assert.That(Loc.TryGetString(real, out var name), Is.True, $"{reagent.ID} has no real name.");
                    Assert.That(reagent.LocalizedName, Is.Not.EqualTo(name), $"The server reads {reagent.ID}'s real name.");
                    Assert.That(reagent.LocalizedDescription, Is.Not.EqualTo(Loc.GetString($"{real}.desc")), $"The server reads {reagent.ID}'s real description.");
                }

                Assert.That(adult, Does.Contain("Pomelustine"));
                Assert.That(adult, Does.Contain(Drink));

                foreach (var reagent in server.ProtoMan.EnumeratePrototypes<ReagentPrototype>())
                {
                    if (reagent.Metabolisms == null || reagent.WgAdult != null)
                        continue;

                    foreach (var made in reagent.Metabolisms.SelectMany(entry => entry.Value.Effects).OfType<Content.Server.EntityEffects.Effects.AdjustReagent>())
                    {
                        Assert.That(made.Reagent == null || made.Amount <= 0 || !adult.Contains(made.Reagent), Is.True, $"{reagent.ID} makes {made.Reagent}.");
                    }
                }

                foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || !proto.TryComp<WGAdultContentComponent>(out var content, factory))
                        continue;

                    Assert.That(content.Look, Is.Not.Null, proto.ID);
                    Assert.That(Loc.TryGetString(content.Look!.Text, out var name), Is.True, $"{proto.ID} has no real name.");
                    Assert.That(proto.Name, Is.Not.EqualTo(name), $"{proto.ID}'s own name isn't plain.");
                    Assert.That(proto.Description, Is.Not.EqualTo(Loc.GetString($"{content.Look.Text}.desc")), $"{proto.ID}'s own description isn't plain.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
