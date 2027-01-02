#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Augments;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Machines;
using Content.Server._WG.Psionics.Ways;
using Content.Server._WG.WolfChem.Neuroware;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._Goobstation.DoAfter;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Ways;
using Content.Shared._WG.WolfChem.Neuroware;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Actions;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Emp;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Preferences;
using Content.Shared.Slippery;
using Content.Shared.Traits;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>
/// Augments go dormant in an Esper. Every power stays, any limb and organ works as a plain one, and nothing else an augment does
/// is done, until its owner is no Esper any more or it is in somebody else.
/// </summary>
[TestFixture]
[TestOf(typeof(WGDormantAugmentsSystem))]
public sealed class WGPsionicDormantAugmentsTest
{
    private const string Hush = "WGPsionicHush";
    private const string Human = "MobHuman";

    /// <summary>
    /// Goes through the catalogue, so an augment added later is tried too. Each is fitted to somebody who becomes an Esper with
    /// it switched on, and to somebody who is one already.
    /// </summary>
    [Test]
    public async Task NoAugmentInTheGameGivesAnEsperAnything()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var augments = server.System<WGAugmentSystem>();
        var catalogue = new List<WGAugmentPrototype>();
        var wrong = new List<string>();
        EntityUid ordinary = default;
        Able plain = default!, esper = default!;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            catalogue.AddRange(server.ProtoMan.EnumeratePrototypes<WGAugmentPrototype>()
                .Where(augment => !pair.IsTestPrototype<WGAugmentPrototype>(augment.ID)).OrderBy(augment => augment.ID));
            ordinary = entMan.SpawnAttachedTo(Human, map.GridCoords);
            plain = Look(server, ordinary);
            psionics.MakePsion(ordinary, 6, Hush);
            esper = Look(server, ordinary);
        });
        Assert.That(catalogue, Has.Count.GreaterThan(50));

        foreach (var augment in catalogue)
        {
            EntityUid early = default, late = default;
            Able working = default!;
            List<ProtoId<WGAugmentPrototype>> installed = new();
            await server.WaitAssertion(() =>
            {
                early = entMan.SpawnAttachedTo(Human, map.GridCoords);
                Fit(server, early, augment.ID);
                working = Look(server, early);
                installed = augments.ReadInstalled(early);
                // The chest chassis only makes room for another implant.
                if (augment.Price > 0 && augment.Kind != WGAugmentKind.Plating && !Gains(working, plain).Any())
                    wrong.Add($"{augment.ID} gives something that this test can't see.");

                late = entMan.SpawnAttachedTo(Human, map.GridCoords);
                psionics.MakePsion(late, 6, Hush);
                Fit(server, late, augment.ID);
                SwitchOn(server, early, plain);
                psionics.MakePsion(early, 6, Hush);
            });

            // An action or a tool that is taken away goes at the end of the tick.
            await pair.RunTicksSync(1);
            await server.WaitAssertion(() =>
            {
                foreach (var (who, body) in new[] { ("somebody who became an Esper", early), ("an Esper it is fitted to", late) })
                {
                    var now = Look(server, body);
                    var likewise = Look(server, ordinary);
                    // A halo that was thrown already goes off, and holds them in its shield until it does.
                    var gives = now.Has.Except(esper.Has).Except(likewise.Has).Except(["has WGHaloArming"]).Concat(Better(now, esper)).ToList();
                    if (gives.Count > 0)
                        wrong.Add($"{augment.ID} gives {who} something: {string.Join(", ", gives)}.");

                    // What a plain organ does and an augment never did, it doesn't do now either. Nor is any prosthetic hand quite as
                    // quick as a human's own.
                    var takes = likewise.Has.Except(now.Has).Where(working.Has.Contains)
                        .Concat(Better(plain, now).Intersect(Better(working, now)).Except(["working"])).ToList();
                    if (takes.Count > 0)
                        wrong.Add($"{augment.ID} takes something from {who}: {string.Join(", ", takes)}.");
                    if (!augments.ReadInstalled(body).SequenceEqual(installed))
                        wrong.Add($"{augment.ID} isn't in {who} any more.");
                    psionics.RemovePsion(body);
                }
            });

            await pair.RunTicksSync(1);
            await server.WaitAssertion(() =>
            {
                foreach (var (how, body) in new[] { ("was switched on when it went dormant", early), ("was fitted dormant", late) })
                {
                    var now = Look(server, body);
                    var missing = working.Has.Except(plain.Has).Except(now.Has).Concat(Better(working, now)).ToList();
                    if (missing.Count > 0)
                        wrong.Add($"{augment.ID} {how} and didn't all come back: {string.Join(", ", missing)}.");
                    entMan.DeleteEntity(body);
                }
            });
        }

        Assert.That(wrong, Is.Empty, string.Join('\n', wrong));
        await server.WaitPost(() => entMan.DeleteEntity(ordinary));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnEsperWithAugmentsHasEveryPowerAndIsToldOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var hooks = server.System<WGPsionicBodyHooks>();
        EntityUid mob = default, somebody = default;
        WGPsionComponent psion = default!;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.SpawnAttachedTo(Human, map.GridCoords);
            somebody = entMan.SpawnAttachedTo(Human, map.GridCoords);
            foreach (var augment in new[] { "WGAugmentSandevistan", "WGAugmentInternalAirSystem", "WGAugmentSpeedLeftLeg", "WGAugmentJawsOfLifeRightArm", "WGAugmentCyberEyes" })
                Fit(server, mob, augment);

            Assert.That(hooks.HasChrome(mob), "nothing in them counts as an augment.");
            psion = psionics.MakePsion(mob, 6, Hush)!.Value.Comp;
            Assert.That(hooks.HasChrome(mob), Is.False, "a dormant augment still makes them harder to reach.");
            Assert.That(psionics.Capacity(psion), Is.EqualTo(WGPsionicHolds.Capacity(psion.PrimaryDepth)), "their augments cost them Focus.");
            psionics.SetHolds((mob, psion), 6);
            Assert.That(psion.ToldOfChrome, Is.False);
            server.PlayerMan.SetAttachedEntity(server.PlayerMan.Sessions.Single(), mob);
        });

        // Long enough for the count of what is in them, which used to take the Focus away.
        await PoolManager.WaitUntil(server, () => psion.ToldOfChrome, maxTicks: server.Timing.TickRate * 15);
        await server.WaitAssertion(() =>
        {
            Assert.That(psion.ToldOfChrome, "nobody told them.");
            Assert.That(psion.Holds, Is.EqualTo(6), "their Focus went.");
            Assert.That(psionics.BeginStill((mob, psion)), "they can't Be Still.");
            Assert.That(psionics.TryCast((mob, psion), "WGPsionicHush", somebody, null), "nothing answers them.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(somebody);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AToolFoldsAwayAndTheArmStillWorks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var bodies = server.System<SharedBodySystem>();
        var hands = server.System<SharedHandsSystem>();
        var deployables = server.System<WGDeployableImplantSystem>();
        EntityUid mob = default, crowbar = default;
        WGToolArmComponent tool = default!;
        Hand held = default!;

        await server.WaitAssertion(() =>
        {
            mob = entMan.SpawnAttachedTo(Human, map.GridCoords);
            crowbar = entMan.SpawnAttachedTo("Crowbar", map.GridCoords);
            Fit(server, mob, "WGAugmentJawsOfLifeRightArm");
            Fit(server, mob, "WGAugmentRightToolArm");
            var arm = bodies.GetBodyChildrenOfType(mob, BodyPartType.Arm, symmetry: BodyPartSymmetry.Right).Single();
            tool = entMan.GetComponent<WGToolArmComponent>(arm.Id);
            Assert.That(deployables.Pick(mob, tool.ActionEntity!.Value, 0), "no tool folds out.");
            held = hands.EnumerateHands(mob).Single(hand => hand.HeldEntity != null);
            psionics.MakePsion(mob);
            Assert.That(arm.Component.Enabled, "the arm went limp.");
        });

        await pair.RunTicksSync(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(held.HeldEntity, Is.Null, "the tool stayed out.");
            Assert.That(hands.EnumerateHands(mob).Count(), Is.EqualTo(2), "a hand is gone.");
            Assert.That(hands.TryPickup(mob, crowbar, held, checkActionBlocker: false), "the arm holds nothing.");
            Assert.That(tool.ActionEntity is { } action && deployables.Pick(mob, action, 0), Is.False, "a tool folds out of a dormant arm.");
            entMan.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Whatever switches an augment off for a while has it come back as it was, and here that is dormant.</summary>
    [Test]
    public async Task NothingWakesAfterAPulseOrABlackout()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var bodies = server.System<SharedBodySystem>();
        EntityUid mob = default, other = default;
        var gives = new List<string>();
        var metal = new List<CyberneticsComponent>();

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            other = entMan.SpawnAttachedTo(Human, map.GridCoords);
            mob = entMan.SpawnAttachedTo(Human, map.GridCoords);
            foreach (var augment in new[]
                     {
                         "WGAugmentJawsOfLifeLeftArm", "WGAugmentLeftArmLaser", "WGAugmentSpeedLeftLeg", "WGAugmentSpeedRightLeg", "WGAugmentThermalTintEyes",
                         "WGAugmentDermalArmor", "WGAugmentOpticalCamo", "WGAugmentLeftMagSole", "WGAugmentRightSmartlink",
                     })
            {
                Fit(server, mob, augment);
            }

            gives = Gains(Look(server, mob), Look(server, other)).ToList();
            Assert.That(gives, Has.Count.GreaterThan(8), "they give too little for this to prove anything.");
            psionics.MakePsion(mob, 6, Hush);
            foreach (var uid in bodies.GetBodyChildren(mob).Select(part => part.Id).Concat(bodies.GetBodyOrgans(mob).Select(organ => organ.Id)).ToList())
            {
                server.System<SharedEmpSystem>().DoEmpEffects(uid, 1000f, TimeSpan.FromSeconds(1));
                if (entMan.TryGetComponent<CyberneticsComponent>(uid, out var one))
                    metal.Add(one);
            }

            Assert.That(metal, Has.Count.GreaterThan(3));
            Assert.That(metal.All(one => one.Disabled), "the pulse did nothing.");
        });

        await PoolManager.WaitUntil(server, () => metal.All(one => !one.Disabled), maxTicks: server.Timing.TickRate * 5);
        await server.WaitAssertion(() =>
        {
            Assert.That(metal.All(one => !one.Disabled), "a limb stayed limp.");
            Assert.That(Look(server, mob).Has.Intersect(gives), Is.Empty, "a pulse woke something.");
            server.System<WGPsionicMachinesSystem>().Seize(mob, TimeSpan.FromSeconds(1));
        });

        await pair.RunTicksSync(server.Timing.TickRate * 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGAugmentsOffComponent>(mob), Is.False);
            Assert.That(bodies.GetBodyChildren(mob).All(part => part.Component.Enabled), "Blackout left a limb limp.");
            Assert.That(Look(server, mob).Has.Intersect(gives), Is.Empty, "Blackout woke something.");
            Assert.That(Better(Look(server, mob), Look(server, other)), Is.Empty, "Blackout or a pulse left them better at something.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(other);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Neural Jack trait is an augment too, though it is no part and no organ.</summary>
    [Test]
    public async Task ANeuralJackTakesNoSticksFromAnEsper()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var neuroware = server.System<WGNeurowareSystem>();

        await server.WaitAssertion(() =>
        {
            var mob = entMan.SpawnAttachedTo(Human, map.GridCoords);
            entMan.AddComponents(mob, server.ProtoMan.Index<TraitPrototype>("WGNeuralJack").Components, false);
            var stick = entMan.SpawnAttachedTo("WGNeurowareStickWhiteline", map.GridCoords);
            var program = new Entity<WGNeurowareStickComponent>(stick, entMan.GetComponent<WGNeurowareStickComponent>(stick));
            Assert.That(neuroware.TryStartLoad(program, mob, mob), "the jack takes nothing from anybody.");

            psionics.MakePsion(mob);
            var loads = program.Comp.Loads;
            Assert.That(neuroware.Load(program, mob, mob), Is.False, "a dormant jack took a stick.");
            Assert.That(program.Comp.Loads, Is.EqualTo(loads), "a stick was spent on a dormant jack.");
            psionics.RemovePsion(mob);
            Assert.That(neuroware.Load(program, mob, mob), "the jack stayed dormant in somebody who is no Esper.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(stick);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ADormantLimbWorksInSomebodyElse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var bodies = server.System<SharedBodySystem>();

        await server.WaitAssertion(() =>
        {
            var esper = entMan.SpawnAttachedTo(Human, map.GridCoords);
            var other = entMan.SpawnAttachedTo(Human, map.GridCoords);
            var model = entMan.SpawnAttachedTo(Human, map.GridCoords);
            foreach (var augment in new[] { "WGAugmentSpeedLeftLeg", "WGAugmentScrubberLiver" })
            {
                Fit(server, esper, augment);
                Fit(server, model, augment);
            }

            psionics.MakePsion(esper);
            Swap(esper, other);
            Assert.That(Look(server, model).Has.Except(Look(server, other).Has).Concat(Better(Look(server, model), Look(server, other))), Is.Empty,
                "a dormant leg or liver stays dormant in somebody who is no Esper.");

            // And the other way: it is dormant from the moment it is in an Esper.
            var plain = Look(server, esper);
            Swap(other, esper);
            Assert.That(Gains(Look(server, esper), plain).Concat(Better(Look(server, esper), plain)), Is.Empty, "a leg or a liver from somebody else works in an Esper.");
            entMan.DeleteEntity(esper);
            entMan.DeleteEntity(other);
            entMan.DeleteEntity(model);
        });

        await pair.CleanReturnAsync();
        return;

        // Each gets the other's left leg and liver.
        void Swap(EntityUid from, EntityUid to)
        {
            var root = (from: bodies.GetRootPartOrNull(from)!.Value, to: bodies.GetRootPartOrNull(to)!.Value);
            var legs = (from: Leg(from), to: Leg(to));
            var slot = bodies.GetSlotFromBodyPart(entMan.GetComponent<BodyPartComponent>(legs.from));
            Assert.That(bodies.DetachPart(root.from.Entity, slot, legs.from) && bodies.DetachPart(root.to.Entity, slot, legs.to), "a leg won't come off.");
            Assert.That(bodies.AttachPart(root.to.Entity, slot, legs.from) && bodies.AttachPart(root.from.Entity, slot, legs.to), "a leg won't go on.");
            var livers = (from: Liver(from), to: Liver(to));
            Assert.That(bodies.RemoveOrgan(livers.from) && bodies.RemoveOrgan(livers.to), "a liver won't come out.");
            Assert.That(bodies.InsertOrgan(root.to.Entity, livers.from, "liver") && bodies.InsertOrgan(root.from.Entity, livers.to, "liver"), "a liver won't go in.");
        }

        EntityUid Leg(EntityUid body) => bodies.GetBodyChildrenOfType(body, BodyPartType.Leg, symmetry: BodyPartSymmetry.Left).Single().Id;
        EntityUid Liver(EntityUid body) => bodies.GetBodyOrgans(body).Single(organ => organ.Component.SlotId == "liver").Id;
    }

    /// <summary>What somebody has of their own isn't the leg's to take, though the leg would have given the same.</summary>
    [Test]
    public async Task TheirOwnStaysWhenADormantLegComesOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var bodies = server.System<SharedBodySystem>();

        await server.WaitAssertion(() =>
        {
            var mob = entMan.SpawnAttachedTo(Human, map.GridCoords);
            entMan.AddComponent<NoSlipComponent>(mob);
            server.System<WGPsionicsSystem>().MakePsion(mob);
            Fit(server, mob, "WGAugmentSpeedLeftLeg");
            var leg = bodies.GetBodyChildrenOfType(mob, BodyPartType.Leg, symmetry: BodyPartSymmetry.Left).Single();
            Assert.That(bodies.DetachPart(bodies.GetRootPartOrNull(mob)!.Value.Entity, bodies.GetSlotFromBodyPart(leg.Component), leg.Id));
            Assert.That(entMan.HasComponent<NoSlipComponent>(mob), "a dormant leg took their own surefootedness with it.");
            entMan.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NobodyDiesOfAHeartGoingDormant()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var mobState = server.System<MobStateSystem>();
        var damage = server.System<DamageableSystem>();
        EntityUid mob = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.SpawnAttachedTo(Human, map.GridCoords);
            Fit(server, mob, "WGAugmentPDVHeart");
            var dead = server.System<MobThresholdSystem>().GetThresholdForState(mob, MobState.Dead);
            damage.SetAllDamage(mob, entMan.GetComponent<DamageableComponent>(mob), FixedPoint2.Zero);
            var hurt = new DamageSpecifier(server.ProtoMan.Index<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Cellular"), dead - 5);
            damage.SetDamage(mob, entMan.GetComponent<DamageableComponent>(mob), hurt);
            Assert.That(mobState.IsDead(mob), Is.False, "they are dead before it begins.");

            server.System<WGPsionicsSystem>().MakePsion(mob);
            Assert.That(entMan.HasComponent<WillToLiveComponent>(mob), "the heart took back what they live by.");
            Assert.That(mobState.IsDead(mob), Is.False, "a dormant heart killed somebody.");
            damage.SetAllDamage(mob, entMan.GetComponent<DamageableComponent>(mob), FixedPoint2.Zero);
        });

        await PoolManager.WaitUntil(server, () => !entMan.HasComponent<WillToLiveComponent>(mob), maxTicks: server.Timing.TickRate * 15);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WillToLiveComponent>(mob), Is.False, "a dormant heart keeps on giving once they have healed.");
            Assert.That(mobState.IsAlive(mob));
            entMan.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Dormant lungs breathe what the body's own would, whatever its species breathes.</summary>
    [Test]
    [TestCase("MobHuman")]
    [TestCase("MobVox")]
    [TestCase("MobSlimePerson")]
    public async Task DormantOrgansDoTheWorkOfTheirOwn(string species)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        EntityUid own = default, metal = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            own = entMan.SpawnAttachedTo(species, map.GridCoords);
            metal = entMan.SpawnAttachedTo(species, map.GridCoords);
            psionics.MakePsion(own);
            psionics.MakePsion(metal);
            Fit(server, metal, "WGAugmentInternalAirSystem");
            Assert.That(server.System<SharedBodySystem>().GetBodyOrgans(metal).Any(organ => entMan.HasComponent<WGDormantOrganComponent>(organ.Id)), "the lungs aren't in, or aren't dormant.");
            Assert.That(Look(server, metal).Has, Is.EquivalentTo(Look(server, own).Has));
        });

        await pair.RunTicksSync(server.Timing.TickRate * 10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<RespiratorComponent>(metal).Saturation, Is.EqualTo(entMan.GetComponent<RespiratorComponent>(own).Saturation).Within(1f),
                "dormant lungs don't breathe as their own would.");
            entMan.DeleteEntity(own);
            entMan.DeleteEntity(metal);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What somebody chooses wakes them, augments or not. The relic, which nobody asked, passes by whoever would lose theirs.</summary>
    [Test]
    public async Task AugmentsKeepNobodyFromWaking()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var bodies = server.System<SharedBodySystem>();
        var minds = server.System<SharedMindSystem>();

        await server.WaitAssertion(() =>
        {
            var trait = Person(new Vector2(300f, 0f), "WGAugmentDexLeftHand");
            entMan.AddComponent<WGStillMindComponent>(trait);
            Assert.That(psionics.IsPsion(trait), "the trait does nothing for somebody with an augment.");

            var patient = Person(new Vector2(310f, 0f), "WGAugmentDexLeftHand");
            var head = bodies.GetBodyChildrenOfType(patient, BodyPartType.Head).First().Id;
            Assert.That(bodies.TryCreateOrganSlot(head, "psionic_lobe", out _));
            Assert.That(bodies.InsertOrgan(head, entMan.SpawnAttachedTo("WGOrganPsionicLobe", map.GridCoords), "psionic_lobe"));
            Assert.That(psionics.IsPsion(patient), "the lobe does nothing for somebody with an augment.");

            var bought = Person(new Vector2(320f, 0f), "WGAugmentDexLeftHand");
            var prosthetic = Person(new Vector2(320f, 1f), "WGAugmentCyberLeftHand");
            Assert.That(server.System<WGXAEStillnessSystem>().Wake(new MapCoordinates(new Vector2(320f, 0f), map.MapId), 4f, 1f), Is.EqualTo(1));
            Assert.That(psionics.IsPsion(bought), Is.False, "the relic put somebody's augments to sleep unasked.");
            Assert.That(psionics.IsPsion(prosthetic), "the relic passed by somebody with a plain prosthetic.");

            foreach (var mob in new[] { trait, patient, bought, prosthetic })
            {
                if (minds.TryGetMind(mob, out var mind, out _))
                    entMan.DeleteEntity(mind);
                entMan.DeleteEntity(mob);
            }
        });

        await pair.CleanReturnAsync();
        return;

        EntityUid Person(Vector2 at, string augment)
        {
            var mob = entMan.Spawn(Human, new MapCoordinates(at, map.MapId));
            Fit(server, mob, augment);
            minds.TransferTo(minds.CreateMind(null), mob);
            return mob;
        }
    }

    /// <summary>Fits an augment to a body, into the part it goes in.</summary>
    private static void Fit(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid body, string id)
    {
        var augment = server.ProtoMan.Index<WGAugmentPrototype>(id);
        if (augment.Autosurgeon is { } kit)
        {
            Assert.That(server.ProtoMan.Index(kit).TryComp<AutoSurgeonComponent>(out var surgeon, server.EntMan.ComponentFactory));
            Assert.That(server.System<AutoSurgeonSystem>().WgApplyUpgrade(body, surgeon!), $"{id} wasn't fitted.");
            return;
        }

        // Through a profile, which leaves alone every place it names nothing for.
        var picks = new Dictionary<WGAugmentPlace, WGAugmentChoice> { [augment.Slot] = new(id, null) };
        var species = server.EntMan.GetComponent<HumanoidAppearanceComponent>(body).Species;
        var ev = new WGApplyAugmentsEvent(HumanoidCharacterProfile.DefaultWithSpecies(species).WithAugments(picks));
        server.EntMan.EventBus.RaiseLocalEvent(body, ref ev);
    }

    /// <summary>Uses every action a body has that a plain one hasn't and that asks for no target.</summary>
    private static void SwitchOn(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid body, Able plain)
    {
        var actions = server.System<SharedActionsSystem>();
        foreach (var (uid, _) in actions.GetActions(body).ToList())
        {
            if (server.EntMan.TryGetComponent<InstantActionComponent>(uid, out var action) && !plain.Has.Contains(CanUse(server.EntMan, uid)))
                actions.PerformAction(body, null, uid, action, action.BaseEvent, server.Timing.CurTime, false);
        }
    }

    private static string CanUse(IEntityManager entMan, EntityUid action)
    {
        return $"can use {entMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID}";
    }

    /// <summary>What a body has, in words, and how good it is at things, the higher the better.</summary>
    private sealed record Able(HashSet<string> Has, Dictionary<string, float> Skill);

    /// <summary>What one body has that another hasn't.</summary>
    private static IEnumerable<string> Gains(Able one, Able other)
    {
        return one.Has.Except(other.Has).Concat(Better(one, other));
    }

    /// <summary>What one body is better at than another.</summary>
    private static IEnumerable<string> Better(Able one, Able other)
    {
        return one.Skill.Where(skill => skill.Value > other.Skill.GetValueOrDefault(skill.Key) + 0.001f).Select(skill => skill.Key);
    }

    private static Able Look(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid body)
    {
        var entMan = server.EntMan;
        var has = entMan.GetComponents(body).Select(comp => $"has {entMan.ComponentFactory.GetComponentName(comp.GetType())}").ToHashSet();
        foreach (var (action, _) in server.System<SharedActionsSystem>().GetActions(body))
            has.Add(CanUse(entMan, action));

        foreach (var hand in server.System<SharedHandsSystem>().EnumerateHands(body))
        {
            if (hand.HeldEntity is { } held)
                has.Add($"holds {entMan.GetComponent<MetaDataComponent>(held).EntityPrototype?.ID}");
        }

        foreach (var (organ, comp) in server.System<SharedBodySystem>().GetBodyOrgans(body))
        {
            if (!entMan.TryGetComponent<MetabolizerComponent>(organ, out var metabolizer))
                continue;

            var types = metabolizer.MetabolizerTypes;
            var groups = metabolizer.MetabolismGroups;
            var clears = entMan.TryGetComponent<WolfmedOrganComponent>(organ, out var health) ? health.ClearanceFactor : 1f;
            has.Add($"{comp.SlotId}: {string.Join(' ', (types ?? new()).Select(type => type.Id).Order())}, {metabolizer.MaxReagentsProcessable} at a time every {metabolizer.UpdateInterval}, "
                    + $"{string.Join(' ', (groups ?? new()).Select(group => $"{group.Id.Id} {group.MetabolismRateModifier}").Order())}, clears {clears}");
        }

        var speed = entMan.GetComponent<MovementSpeedModifierComponent>(body);
        var work = new GetDoAfterDelayMultiplierEvent();
        entMan.EventBus.RaiseLocalEvent(body, work);
        server.System<MobThresholdSystem>().TryGetThresholdForState(body, MobState.Dead, out var dead);
        entMan.TryGetComponent<MeleeWeaponComponent>(body, out var fists);
        return new Able(has, new Dictionary<string, float>
        {
            ["walking"] = speed.BaseWalkSpeed,
            ["running"] = speed.BaseSprintSpeed,
            ["picking up speed"] = speed.BaseAcceleration,
            ["working"] = 1f / work.Multiplier,
            ["not tiring"] = entMan.GetComponent<StaminaComponent>(body).CritThreshold,
            ["not dying"] = dead?.Float() ?? 0f,
            ["hitting"] = fists == null ? 0f : fists.Damage.GetTotal().Float() * fists.AttackRate,
        });
    }
}
