#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Psionics.Mind;
using Content.Client._WG.Psionics.Wheel;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Afloat;
using Content.Server._WG.Psionics.Focus;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Hush;
using Content.Server._WG.Psionics.Machines;
using Content.Server._WG.Psionics.Manifest;
using Content.Server._WG.Psionics.Mend;
using Content.Server._WG.Psionics.Undercurrent;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Carrying;
using Content.Server.Power.Components;
using Content.Server.Storage.EntitySystems;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Carried;
using Content.Shared.Alert;
using Content.Shared.Buckle;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Mind;
using Content.Shared.Nyanotrasen.Item.PseudoItem;
using Content.Shared.Preferences;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.UserInterface;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>No power answers an Esper in a bag, on a shoulder, in somebody's arms or inside a body, whatever they are.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicCarriedSystem))]
public sealed class WGPsionicCarriedTest
{
    private const string Look = WGPsionicUndertowSystem.Look;
    private const string Bag = "ClothingBackpackDuffel";

    [Test]
    public async Task NothingAnswersAnEsperWhoIsCarried()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var undertow = server.System<WGPsionicUndertowSystem>();
        var carried = server.System<WGPsionicCarriedSystem>();
        var containers = server.System<SharedContainerSystem>();
        var transform = server.System<SharedTransformSystem>();
        var buckle = server.System<SharedBuckleSystem>();
        var carrying = server.System<CarryingSystem>();
        var lockers = server.System<EntityStorageSystem>();
        var verbs = server.System<SharedVerbSystem>();
        var spare = new List<EntityUid>();
        EntityUid small = default, big = default;
        Entity<WGPsionComponent> ent = default;

        // An Avali Esper and a very large human, who is an Esper as well.
        await server.WaitPost(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            small = Place("MobAvali");
            big = Place("MobHuman");
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            server.System<SharedHumanoidAppearanceSystem>().LoadProfile(big,
                profile.WithCharacterAppearance(profile.Appearance.WithWidth(2f).WithHeight(2f)));
            ent = psionics.MakePsion(small, 2, "WGPsionicKinesis")!.Value;
            psionics.MakePsion(big, 1, "WGPsionicEcho");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Ask(true, "on their own feet");

            // The way players do it: a small species climbs into a bag.
            var bag = Place(Bag);
            Assert.That(server.System<SharedPseudoItemSystem>().TryInsert(bag, small, entMan.GetComponent<PseudoItemComponent>(small)),
                "an Avali no longer fits in a duffel bag.");
            Ask(false, "in a bag on the floor");
            var locker = Place("LockerMedical");
            Assert.That(lockers.Insert(bag, locker));
            Ask(false, "in a bag in a locker");
            lockers.Remove(bag, locker);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(big, bag, checkActionBlocker: false));
            Ask(false, "in a bag in somebody's hand");
            Down();
            Ask(true, "out of the bag");
            server.System<SharedHandsSystem>().TryDrop(big, bag, checkActionBlocker: false);

            Assert.That(lockers.Insert(small, locker));
            Ask(true, "in a locker");
            lockers.Remove(small, locker);

            var chair = Place("ChairFolding");
            Assert.That(buckle.TryBuckle(small, small, chair));
            Ask(true, "on a folding chair");
            buckle.Unbuckle(small, small);
            spare.AddRange([bag, locker, chair]);

            Verb(small, big, "wg-size-ride-offer");
            Verb(big, small, "wg-size-ride-accept");
            Assert.That(buckle.IsBuckled(small), "they never got on.");
            Ask(false, "on somebody's shoulders");
            Below("an Esper with somebody on their shoulders");
            Verb(big, small, "wg-size-ride-end");
            Ask(true, "off their shoulders");
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(carrying.TryCarry(big, small), "nobody could pick them up.");
            Ask(false, "in somebody's arms");
            Below("an Esper with somebody in their arms");
            carrying.DropCarried(big, small);
            Ask(true, "put down again");

            // Where a borer lives, and whatever else gets inside somebody.
            Assert.That(containers.Insert(small, containers.EnsureContainer<Container>(big, "wg-test-inside"), force: true));
            Ask(false, "inside somebody");
            Down();

            // A robot with a seat is only that, until somebody is at home in it.
            var robot = Place("MobTaxiBot");
            transform.SetParent(small, robot);
            Ask(true, "on a robot nobody plays");
            Down();
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(null), robot);
            transform.SetParent(small, robot);
            Ask(false, "on a robot somebody plays");
            Down();
            Ask(true, "back on their own feet");
            foreach (var uid in spare.Append(robot).Append(small).Append(big))
            {
                entMan.DeleteEntity(uid);
            }
        });

        await pair.CleanReturnAsync();
        return;

        EntityUid Place(string id) => entMan.SpawnAttachedTo(id, map.GridCoords);

        void Verb(EntityUid target, EntityUid user, string key)
        {
            verbs.GetLocalVerbs(target, user, typeof(AlternativeVerb)).Single(v => v.Text == Loc.GetString(key)).Act!();
        }

        void Down()
        {
            containers.TryRemoveFromContainer(small, true);
            transform.SetCoordinates(small, map.GridCoords);
        }

        void Ask(bool answers, string where)
        {
            Assert.Multiple(() =>
            {
                Assert.That(carried.IsCarried(small), Is.EqualTo(!answers), $"{where}: carried or not.");
                Assert.That(psionics.TryCast(ent, Look, null, null), Is.EqualTo(answers), $"{where}: a power.");
                Assert.That(undertow.IsLooking(small), Is.EqualTo(answers), $"{where}: Sense.");
                Assert.That(psionics.BeginStill(ent), Is.EqualTo(answers), $"{where}: Be Still.");
                Assert.That(Grey(), Is.EqualTo(!answers), $"{where}: the hex.");
            });
            if (undertow.IsLooking(small))
                undertow.ToggleLook(small);
            psionics.EndStill(ent);
        }

        // Whoever carries them loses nothing, and can still reach the one they carry.
        void Below(string who)
        {
            var esper = (big, entMan.GetComponent<WGPsionComponent>(big));
            Assert.That(carried.IsCarried(big), Is.False, who);
            psionics.SetHolds(esper, 1);
            Assert.That(psionics.TryCast(esper, "WGPsionicRead", small, null), $"{who} can't use a power on them.");
        }

        bool Grey()
        {
            var alerts = server.System<AlertsSystem>();
            var key = AlertKey.ForCategory("WGPsionicHolds");
            return alerts.TryGetAlertState(small, key, out var state) && state.Severity == alerts.GetMaxSeverity(state.Type);
        }
    }

    [Test]
    public async Task WhatWasRunningStopsWhenTheyAreCarriedOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var containers = server.System<SharedContainerSystem>();
        var espers = new Dictionary<string, Entity<WGPsionComponent>>();
        var spare = new List<EntityUid>();
        EntityUid bar = default, floating = default, lamp = default, console = default, patient = default, friend = default;

        await server.WaitPost(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            foreach (var (what, discipline) in new[]
                     {
                         ("sense", "WGPsionicEcho"), ("sink", "WGPsionicEcho"), ("still", "WGPsionicEcho"), ("reach", "WGPsionicEcho"),
                         ("grip", "WGPsionicKinesis"), ("manifest", "WGPsionicKinesis"), ("rouse", "WGPsionicNull"),
                         ("override", "WGPsionicNull"), ("voice", "WGPsionicHush"), ("sounding", "WGPsionicMend"),
                         ("afloat", "WGPsionicMend"),
                     })
            {
                // Out of each other's way, so only what is asked for is ever in reach.
                var ent = psionics.MakePsion(Place("MobHuman", espers.Count, 0f), 2, discipline)!.Value;
                psionics.SetHolds(ent, 2);
                espers.Add(what, ent);
            }

            bar = Beside("Crowbar", "grip");
            floating = Beside("Crowbar", "afloat");
            lamp = Beside("Poweredlight", "rouse");
            console = Beside("ComputerCrewMonitoring", "override");
            entMan.GetComponent<ApcPowerReceiverComponent>(console).NeedsPower = false;
            patient = Beside("MobHuman", "sounding");
            friend = Beside("MobHuman", "reach");
            var consent = entMan.EnsureComponent<ConsentComponent>(friend);
            consent.ConsentSettings.Toggles[WGUndercurrentSystem.Gentle] = "on";
            consent.ConsentSettings.Toggles[WGUndercurrentSystem.AskFirst] = "off";
        });

        // Machines see their power about a second later.
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2f));
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Cast("sense", Look);
                Cast("sink", WGPsionicUndertowSystem.Sink);
                Assert.That(psionics.BeginStill(espers["still"]), "they couldn't Be Still.");
                Cast("reach", "WGPsionicReach", friend);
                Cast("grip", "WGPsionicGrip", bar);
                Cast("manifest", "WGPsionicManifest");
                Cast("rouse", "WGPsionicRouse", lamp);
                Cast("override", "WGPsionicOverride", console);
                Assert.That(psionics.TryCast(espers["voice"], "WGPsionicThrowVoice", null, Coordinates("voice")), "a voice wasn't thrown.");
                Cast("sounding", "WGPsionicSounding", patient);
                Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(espers["afloat"], floating, checkActionBlocker: false));
                Cast("afloat", "WGPsionicAfloat");
            });
        });

        // All of it goes on by itself for longer than this.
        await pair.RunTicksSync((int) (server.Timing.TickRate * 1.2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(Running(), Is.EquivalentTo(espers.Keys), "not everything was still running before anybody was carried.");
            foreach (var ent in espers.Values)
            {
                var bag = Place(Bag, 0f, 20f);
                spare.Add(bag);
                Assert.That(containers.Insert(ent.Owner, containers.EnsureContainer<Container>(bag, "wg-test-inside"), force: true));
            }
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 1.2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(Running(), Is.Empty, "these went on from inside a bag.");
            foreach (var uid in espers.Values.Select(ent => ent.Owner).Concat(spare).Concat([bar, floating, lamp, console, patient, friend]))
            {
                entMan.DeleteEntity(uid);
            }
        });

        await pair.CleanReturnAsync();
        return;

        EntityUid Place(string id, float x, float y) => entMan.Spawn(id, new MapCoordinates(new Vector2(3000f + x * 40f, 3000f + y), map.MapId));

        EntityUid Beside(string id, string what) => Place(id, espers.Keys.ToList().IndexOf(what), 2f);

        EntityCoordinates Coordinates(string what) => entMan.GetComponent<TransformComponent>(espers[what]).Coordinates.Offset(new Vector2(0f, 3f));

        void Cast(string what, string power, EntityUid? target = null)
        {
            Assert.That(psionics.TryCast(espers[what], power, target, null), $"{power} didn't answer somebody on their own feet.");
        }

        List<string> Running()
        {
            var on = new List<string>();
            Check("sense", server.System<WGPsionicUndertowSystem>().IsLooking);
            Check("sink", server.System<WGPsionicUndertowSystem>().IsSunk);
            Check("still", uid => entMan.GetComponent<WGPsionComponent>(uid).Still);
            Check("reach", uid => server.System<WGUndercurrentSystem>().IsReaching(uid, friend));
            Check("grip", uid => server.System<WGPsionicFocusSystem>().IsFocused(uid));
            Check("manifest", uid => server.System<SharedHandsSystem>().EnumerateHeld(uid).Any(entMan.HasComponent<WGManifestFormComponent>));
            Check("rouse", uid => server.System<WGPsionicRouseSystem>().RousedBy(uid) == lamp);
            Check("override", uid => server.System<UserInterfaceSystem>().IsUiOpen(console, entMan.GetComponent<ActivatableUIComponent>(console).Key!, uid));
            Check("voice", entMan.HasComponent<WGPsionicThrownVoiceComponent>);
            Check("afloat", uid => server.System<WGPsionicAfloatSystem>().Floating(uid).Count > 0);
            Check("sounding", entMan.HasComponent<WGPsionicSoundingComponent>);
            return on;

            void Check(string what, Func<EntityUid, bool> running)
            {
                if (running(espers[what]))
                    on.Add(what);
            }
        }
    }

    /// <summary>The rule asks where somebody is and not what they are, so it has to hold for every species there is.</summary>
    [Test]
    public async Task ItIsTheSameForEverySpecies()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var carried = server.System<WGPsionicCarriedSystem>();
        var containers = server.System<SharedContainerSystem>();
        var bodies = server.System<WGPsionicBodyHooks>();
        var humanoids = server.System<SharedHumanoidAppearanceSystem>();
        var able = 0;

        foreach (var species in server.ProtoMan.EnumeratePrototypes<SpeciesPrototype>().OrderBy(species => species.ID))
        {
            await server.WaitAssertion(() =>
            {
                var at = new MapCoordinates(new Vector2(-3000f, 3000f), map.MapId);
                var mob = entMan.Spawn(species.Prototype, at);
                var bag = entMan.Spawn(Bag, at);
                // An IPC or a Synth has to be Organic to be an Esper at all, and a borg never is.
                if (bodies.IsMachine(mob) && entMan.HasComponent<HumanoidAppearanceComponent>(mob))
                    humanoids.LoadProfile(mob, HumanoidCharacterProfile.DefaultWithSpecies(species.ID).WithBiotype(WGBiotype.Organic));

                if (psionics.MakePsion(mob, 1) is not { } ent)
                {
                    Assert.That(entMan.HasComponent<BorgChassisComponent>(mob), $"{species.ID} can't be an Esper.");
                    entMan.DeleteEntity(bag);
                    entMan.DeleteEntity(mob);
                    return;
                }

                Assert.Multiple(() =>
                {
                    Assert.That(carried.IsCarried(mob), Is.False, $"{species.ID}, standing.");
                    // A body with powered implants or none of its own gets no power anywhere.
                    if (psionics.TryCast(ent, Look, null, null))
                        able++;

                    Assert.That(containers.Insert(mob, containers.EnsureContainer<Container>(bag, "wg-test-inside"), force: true), species.ID);
                    Assert.That(carried.IsCarried(mob), $"{species.ID}, in a bag.");
                    Assert.That(psionics.TryCast(ent, "WGPsionicSink", null, null) || psionics.TryCast(ent, Look, null, null) || psionics.BeginStill(ent),
                        Is.False, $"{species.ID} used a power in a bag.");
                });
                entMan.DeleteEntity(bag);
                entMan.DeleteEntity(mob);
            });
        }

        Assert.That(able, Is.GreaterThan(20), "hardly any species could use a power standing up, so this proves nothing.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheirEyesOpenAndTheWheelGoesGrey()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, DummyTicker = false });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var containers = server.System<SharedContainerSystem>();
        var undertow = server.System<WGPsionicUndertowSystem>();
        EntityUid mob = default, bag = default;
        await server.WaitPost(() =>
        {
            mob = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            bag = server.EntMan.SpawnAttachedTo(Bag, map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
            var ent = server.System<WGPsionicsSystem>().MakePsion(mob, 2, "WGPsionicKinesis")!.Value;
            server.System<WGPsionicsSystem>().SetHolds(ent, 3);
        });
        await pair.RunTicksSync(20);

        var mind = client.System<WGPsionicMindSystem>();
        var wheel = client.System<WGPsionicWheelSystem>();
        await client.WaitAssertion(() =>
        {
            Assert.That(Shown(), Is.EqualTo((false, true)), "the wheel is grey for somebody standing up.");
            Assert.That(mind.Toggle(), "an Esper can shut their eyes.");
        });
        await Watch();
        await server.WaitAssertion(() =>
        {
            Assert.That(undertow.IsLooking(mob), "Sense comes on with the eyes shut.");
            Assert.That(containers.Insert(mob, containers.EnsureContainer<Container>(bag, "wg-test-inside"), force: true));
        });
        await Watch();
        await client.WaitAssertion(() =>
        {
            Assert.That(mind.Inside, Is.False, "their eyes stayed shut in a bag.");
            Assert.That(mind.Impression, Is.EqualTo(Loc.GetString("wg-mind-carried")), "nobody told them why.");
            Assert.That(mind.Toggle(), Is.False, "they shut their eyes in a bag.");
            Assert.That(Shown(), Is.EqualTo((true, false)), "the wheel offers powers in a bag.");
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(undertow.IsLooking(mob), Is.False, "Sense stayed on in a bag.");
            containers.TryRemoveFromContainer(mob, true);
        });
        await Watch();
        await client.WaitAssertion(() =>
        {
            Assert.That(Shown(), Is.EqualTo((false, true)), "the wheel stayed grey out of the bag.");
            Assert.That(mind.Toggle(), "their eyes won't shut out of the bag.");
        });
        await pair.CleanReturnAsync();
        return;

        // Whether the wheel says they are shut out, and whether any cell on it would do something.
        (bool Shut, bool Any) Shown()
        {
            var view = new WGPsionicWheelView();
            wheel.Refresh(view);
            return (view.Shut, view.Cells.Any(view.Usable));
        }

        async Task Watch()
        {
            for (var i = 0; i < 20; i++)
            {
                await pair.RunTicksSync(1);
                await client.WaitPost(() => mind.FrameUpdate(0.1f));
            }
        }
    }
}
