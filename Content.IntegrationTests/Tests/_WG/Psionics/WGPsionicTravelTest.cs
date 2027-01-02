#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Afloat;
using Content.Server._WG.Psionics.Counters;
using Content.Server._WG.Psionics.Echo;
using Content.Server._WG.Psionics.Focus;
using Content.Server._WG.Psionics.Fold;
using Content.Server._WG.Psionics.Heat;
using Content.Server._WG.Psionics.Hush;
using Content.Server._WG.Psionics.Keystones;
using Content.Server._WG.Psionics.Kinesis;
using Content.Server._WG.Psionics.Lab;
using Content.Server._WG.Psionics.Machines;
using Content.Server._WG.Psionics.Mend;
using Content.Server._WG.Psionics.Pair;
using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.Psionics.Response;
using Content.Server._WG.Psionics.Stasis;
using Content.Server._WG.Psionics.Strain;
using Content.Server._WG.Psionics.Travel;
using Content.Server._WG.Psionics.Undercurrent;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Shared._Common.Consent;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Afloat;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared._WG.Psionics.Heat;
using Content.Shared._WG.Psionics.Hush;
using Content.Shared._WG.Psionics.Keystones;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Psionics.Machines;
using Content.Shared._WG.Psionics.Mend;
using Content.Shared._WG.Psionics.Pair;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared._WG.Psionics.Stasis;
using Content.Shared._WG.Psionics.Strain;
using Content.Shared._WG.Psionics.Undercurrent;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics.Ways;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Movement.Components;
using Content.Shared.Stunnable;
using Robust.Shared.Analyzers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>
/// An Esper, or whoever a power of theirs is holding, goes to the other server or into a zone's file in the middle of it. What
/// an Esper keeps up has two ends and only one of them travels, so it has to be over on both.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPsionicTravelSystem))]
public sealed class WGPsionicTravelTest : WolfmedGameTest
{
    private const string Human = "MobHuman";
    private const string Item = "Crowbar";
    private const string Hush = "WGPsionicHush";

    /// <summary>Far enough that no power reaches from one scene into the next.</summary>
    private const int Apart = 30;

    private enum Fate
    {
        /// <summary>Over by the time its bearer stands where they come out.</summary>
        LetsGo,
        /// <summary>Comes along, and ends by its own clock.</summary>
        RunsOut,
        /// <summary>Comes along: it is part of who they are, or its system looks at them again wherever they are.</summary>
        Stays,
        /// <summary>Only on what is in no file.</summary>
        NeverSaved,
    }

    /// <summary>
    /// What becomes on a trip of everything our systems put on somebody or something while the game runs. A new component that is
    /// saved goes in here. One that holds on to somebody else ends on <see cref="WGPsionicLetGoEvent"/> for its Esper and on
    /// WGShardBodyLoadedEvent for whoever it holds. One with a time in it has a TimeOffsetSerializer. One whose end undoes
    /// nothing can be an [UnsavedComponent], and then needs no line.
    /// </summary>
    private static readonly Dictionary<Type, Fate> Fates = new()
    {
        [typeof(WGPsionicCrushedComponent)] = Fate.LetsGo,
        [typeof(WGPsionicExilingComponent)] = Fate.LetsGo,
        [typeof(WGPsionicFloatingComponent)] = Fate.LetsGo,
        [typeof(WGPsionicFocusComponent)] = Fate.LetsGo,
        [typeof(WGPsionicGrippedComponent)] = Fate.LetsGo,
        [typeof(WGPsionicGripperComponent)] = Fate.LetsGo,
        [typeof(WGPsionicHarbourComponent)] = Fate.LetsGo,
        [typeof(WGPsionicHarbouredComponent)] = Fate.LetsGo,
        [typeof(WGPsionicLanceBeamComponent)] = Fate.LetsGo,
        [typeof(WGPsionicLancingComponent)] = Fate.LetsGo,
        [typeof(WGPsionicLiftedComponent)] = Fate.LetsGo,
        [typeof(WGPsionicLookingComponent)] = Fate.LetsGo,
        [typeof(WGPsionicOverridingComponent)] = Fate.LetsGo,
        [typeof(WGPsionicPhantomLimbComponent)] = Fate.LetsGo,
        [typeof(WGPsionicSeamPressComponent)] = Fate.LetsGo,
        [typeof(WGPsionicSoundingComponent)] = Fate.LetsGo,
        [typeof(WGPsionicStaunchedComponent)] = Fate.LetsGo,
        [typeof(WGPsionicStolenVoiceComponent)] = Fate.LetsGo,
        [typeof(WGPsionicSunkComponent)] = Fate.LetsGo,
        [typeof(WGPsionicThrownVoiceComponent)] = Fate.LetsGo,
        [typeof(WGPsionicVigilComponent)] = Fate.LetsGo,

        [typeof(WGFieldBoostComponent)] = Fate.RunsOut,
        [typeof(WGPsionicBarrierComponent)] = Fate.RunsOut,
        [typeof(WGPsionicCarriedHeatComponent)] = Fate.RunsOut,
        [typeof(WGPsionicCatchComponent)] = Fate.RunsOut,
        [typeof(WGPsionicCaughtComponent)] = Fate.RunsOut,
        [typeof(WGPsionicCooledComponent)] = Fate.RunsOut,
        [typeof(WGPsionicDreadComponent)] = Fate.RunsOut,
        [typeof(WGPsionicDulledComponent)] = Fate.RunsOut,
        [typeof(WGPsionicEntangleComponent)] = Fate.RunsOut,
        [typeof(WGPsionicHeldComponent)] = Fate.RunsOut,
        [typeof(WGPsionicHushedComponent)] = Fate.RunsOut,
        [typeof(WGPsionicJammedComponent)] = Fate.RunsOut,
        [typeof(WGPsionicKeptComponent)] = Fate.RunsOut,
        [typeof(WGPsionicLastChanceComponent)] = Fate.RunsOut,
        [typeof(WGPsionicQuickenedComponent)] = Fate.RunsOut,
        [typeof(WGPsionicRingingComponent)] = Fate.RunsOut,
        [typeof(WGPsionicRousedComponent)] = Fate.RunsOut,
        [typeof(WGPsionicSeveredComponent)] = Fate.RunsOut,
        [typeof(WGPsionicSilencedComponent)] = Fate.RunsOut,
        [typeof(WGPsionicSlammingComponent)] = Fate.RunsOut,
        [typeof(WGPsionicSnuffedComponent)] = Fate.RunsOut,
        [typeof(WGPsionicTidedComponent)] = Fate.RunsOut,
        [typeof(WGPsionicTremorComponent)] = Fate.RunsOut,
        [typeof(WGPsionicYankedComponent)] = Fate.RunsOut,

        [typeof(WGChamberOccupantComponent)] = Fate.Stays,
        [typeof(WGEsperInterferedComponent)] = Fate.Stays,
        [typeof(WGFieldExposureComponent)] = Fate.Stays,
        [typeof(WGFloorPresenceComponent)] = Fate.Stays,
        [typeof(WGMindScannedComponent)] = Fate.Stays,
        [typeof(WGPsionComponent)] = Fate.Stays,
        [typeof(WGPsionicAfloatComponent)] = Fate.Stays,
        [typeof(WGPsionicBearingComponent)] = Fate.Stays,
        [typeof(WGPsionicBleedComponent)] = Fate.Stays,
        [typeof(WGPsionicCharacterComponent)] = Fate.Stays,
        [typeof(WGPsionicDrawingComponent)] = Fate.Stays,
        [typeof(WGPsionicFloatingHandsComponent)] = Fate.Stays,
        [typeof(WGPsionicListeningBackComponent)] = Fate.Stays,
        [typeof(WGPsionicLulledComponent)] = Fate.Stays,
        [typeof(WGPsionicPathwaysComponent)] = Fate.Stays,
        [typeof(WGPsionicUndertowSightComponent)] = Fate.Stays,
        [typeof(WGStillMindComponent)] = Fate.Stays,

        [typeof(WGPsionicDeepIslandComponent)] = Fate.NeverSaved,
        [typeof(WGPsionicDeepMapComponent)] = Fate.NeverSaved,
        [typeof(WGPsionicExileComponent)] = Fate.NeverSaved,
        [typeof(WGPsionicFoldExiledComponent)] = Fate.NeverSaved,
        [typeof(WGPsionicKingTideComponent)] = Fate.NeverSaved,
        [typeof(WGPsionicTempestComponent)] = Fate.NeverSaved,
    };

    /// <summary>A length of time, where the others are a moment.</summary>
    private static readonly HashSet<(Type, string)> Durations = new()
    {
        (typeof(WGPsionicCatchComponent), nameof(WGPsionicCatchComponent.Hang)),
        (typeof(WGPsionicTidedComponent), nameof(WGPsionicTidedComponent.Strikes)),
    };

    /// <summary>One power, its Esper and somebody for it.</summary>
    private sealed class Scene
    {
        public WGPsionicPowerPrototype Power = default!;
        public Entity<WGPsionComponent> Psion;
        public EntityUid Target;
        public EntityUid Thing;

        /// <summary>Where the target stands, and where whoever goes comes out.</summary>
        public EntityCoordinates At, There;
        public bool Started;
    }

    public override PoolSettings PoolSettings => new();

    private WGPsionicsSystem Psionics => SEntMan.System<WGPsionicsSystem>();
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();

    /// <summary>Nobody adds something that is saved without thinking of what becomes of it.</summary>
    [Test]
    public async Task EverythingSavedHasAFate()
    {
        await Server.WaitAssertion(() =>
        {
            var onPrototypes = new HashSet<string>(SProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(proto => !Pair.IsTestPrototype(proto)).SelectMany(proto => proto.Components.Keys));
            var ours = SEntMan.ComponentFactory.GetAllRegistrations()
                .Where(reg => reg.Type.Namespace?.Contains("._WG.Psionics") == true && !reg.Type.IsDefined(typeof(UnsavedComponentAttribute), false))
                .Where(reg => !onPrototypes.Contains(reg.Name))
                .Select(reg => reg.Type).ToList();
            Assert.That(ours, Has.Count.GreaterThan(40), "None of our components were found.");
            Assert.Multiple(() =>
            {
                Assert.That(ours.Where(type => !Fates.ContainsKey(type)).Select(type => type.Name), Is.Empty,
                    "These are saved with whoever has them, in a zone's file and on the way to the other server. Say in Fates what becomes of them there.");
                Assert.That(Fates.Keys.Except(ours).Select(type => type.Name), Is.Empty,
                    "These are in Fates for nothing: they are gone, aren't saved, or a prototype has them.");
            });

            // The other server's clock says something else, and so does this one's when a file is read again.
            var fixedTimes = Fates.Where(fate => fate.Value is Fate.RunsOut or Fate.Stays)
                .SelectMany(fate => fate.Key.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(field => field.FieldType == typeof(TimeSpan) || field.FieldType == typeof(TimeSpan?))
                    .Where(field => !Durations.Contains((fate.Key, field.Name)))
                    .Where(field => field.GetCustomAttribute<DataFieldAttribute>() is { } data && data.CustomTypeSerializer != typeof(TimeOffsetSerializer))
                    .Select(field => $"{fate.Key.Name}.{field.Name}"));
            Assert.That(fixedTimes, Is.Empty, "These moments are saved as the clock of one server had them. They need a TimeOffsetSerializer.");
        });
    }

    /// <summary>An Esper goes, with every power there is under way, whether they were told before or only written down.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task AnEsperWhoGoesLetsGoOfEverything(bool warned)
    {
        var (scenes, there) = await Begin();
        var seen = new HashSet<Type>();
        var wrong = new List<string>();
        await Server.WaitPost(() =>
        {
            foreach (var scene in scenes)
            {
                seen.UnionWith(Ours(scene.Psion));
                seen.UnionWith(Ours(scene.Target));
                if (scene.Thing.Valid)
                    seen.UnionWith(Ours(scene.Thing));
            }
        });
        Assert.That(Fates.Where(fate => fate.Value == Fate.LetsGo && !seen.Contains(fate.Key)).Select(fate => fate.Key.Name), Is.Empty,
            "Nobody had any of these, so this test shows nothing for them.");

        var old = scenes.Select(scene => scene.Psion.Owner).ToList();
        var made = await WGPsionicTrip.Take(Pair, scenes.Select(scene => (scene.Psion.Owner, scene.There)).ToList(), warned);
        await RunSeconds(1);
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < scenes.Count; i++)
            {
                var id = scenes[i].Power.ID;
                Look(wrong, $"{id}, the Esper", made[i]);
                Buttons(wrong, $"{id}, the Esper", made[i]);
                if (SEntMan.EntityExists(scenes[i].Target))
                    Look(wrong, $"{id}, who stayed behind", scenes[i].Target);
            }

            wrong.AddRange(Left<WGPsionicAnglerComponent>(old, comp => comp.Psion));
            wrong.AddRange(Left<WGPsionicVoiceComponent>(old, comp => comp.Psion));
            wrong.AddRange(Left<WGPsionicPairedComponent>(old, comp => comp.Psion));
        });
        Assert.That(wrong, Is.Empty, string.Join('\n', wrong));
        await Server.WaitPost(() => SEntMan.DeleteEntity(there));
    }

    /// <summary>Whoever a power holds goes, and the Esper doesn't.</summary>
    [Test]
    public async Task WhoeverIsTakenAwayIsLetGoOf()
    {
        var (scenes, there) = await Begin();
        var wrong = new List<string>();
        await Server.WaitPost(() => scenes.RemoveAll(scene => !Ours(scene.Target).Any()));
        Assert.That(scenes, Has.Count.GreaterThan(10), "Hardly any power does anything to anybody.");

        var made = await WGPsionicTrip.Take(Pair, scenes.Select(scene => (scene.Target, scene.There)).ToList(), true);
        await RunSeconds(1);
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < scenes.Count; i++)
            {
                var id = scenes[i].Power.ID;
                Look(wrong, $"{id}, who was held", made[i]);
                if (SEntMan.TryGetComponent<WGPsionicFocusComponent>(scenes[i].Psion, out var focus) && focus.Target is { } target && !SEntMan.EntityExists(target))
                    wrong.Add($"{id}, the Esper holds on to nobody.");
            }
        });
        Assert.That(wrong, Is.Empty, string.Join('\n', wrong));
        await Server.WaitPost(() => SEntMan.DeleteEntity(there));
    }

    /// <summary>What they are comes out as it went in, with every button once.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task AnEsperComesOutWhole(bool warned)
    {
        var map = await CreateTestMap();
        EntityUid mob = default;
        List<string> before = default!;
        await Server.WaitAssertion(() =>
        {
            mob = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            var psion = Psionics.MakePsion(mob, 6, Hush, "WGPsionicStasis")!.Value;
            Assert.That(Psionics.GrantKeystone(psion, WGPsionicLanceSystem.Power));
            Psionics.SetAstral(psion, true);
            Psionics.SetHolds(psion, 4);
            psion.Comp.Strain = 1;
            psion.Comp.Colour = Color.FromHex("#FF8800");
            psion.Comp.Affinity = "WGPsionicMend";
            psion.Comp.Practice["WGPsionicStillwater"] = 2;
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            before = Describe(mob);
            Assert.That(before, Does.Contain("alert WGPsionicAstral"));
            Assert.That(before, Does.Contain("dormant True"));
        });

        mob = (await WGPsionicTrip.Take(Pair, [(mob, map.GridCoords)], warned))[0];
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(Describe(mob), Is.EquivalentTo(before)));
    }

    /// <summary>A minute is a minute, however long they were away and whatever the clock says there.</summary>
    [Test]
    public async Task WhatRunsOutHasAsLongAsItHad()
    {
        var map = await CreateTestMap();
        EntityUid mob = default;
        TimeSpan left = default;
        await Server.WaitPost(() =>
        {
            mob = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            SEntMan.System<WGPsionicHushSystem>().Hush(mob, TimeSpan.FromSeconds(60));
            left = Left();
        });
        mob = (await WGPsionicTrip.Take(Pair, [(mob, map.GridCoords)], false, 10f))[0];
        await Server.WaitAssertion(() =>
            Assert.That(Left().TotalSeconds, Is.EqualTo(left.TotalSeconds).Within(2), "Time went by for them while they were away."));
        return;

        TimeSpan Left() => SEntMan.GetComponent<WGPsionicHushedComponent>(mob).Until - SGameTiming.CurTime;
    }

    /// <summary>Somebody asleep through Lull sleeps on, and can be woken.</summary>
    [Test]
    public async Task ALulledSleeperCanBeWokenAfterwards()
    {
        var map = await CreateTestMap();
        EntityUid mob = default;
        await Server.WaitAssertion(() =>
        {
            mob = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            Assert.That(SEntMan.System<WGPsionicLullSystem>().Lull(mob, TimeSpan.FromMinutes(5)));
        });
        await RunTicksSync(5);
        mob = (await WGPsionicTrip.Take(Pair, [(mob, map.GridCoords)], false))[0];
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ForcedSleepingComponent>(mob), Is.False, "Nothing would ever end this sleep.");
            SEntMan.System<SleepingSystem>().TryWaking(mob);
            Assert.That(SEntMan.HasComponent<SleepingComponent>(mob), Is.False, "They can't be woken.");
        });
    }

    /// <summary>Whoever was in a cryo pod as a Harbour closed could never die again.</summary>
    [Test]
    public async Task AHarbourThatClosedMeanwhileHoldsNobody()
    {
        var map = await CreateTestMap();
        EntityUid mob = default, friend = default, hold = default;
        await Server.WaitAssertion(() =>
        {
            mob = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            friend = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            var psion = Psionics.MakePsion(mob, 6, "WGPsionicMend")!.Value;
            Psionics.SetHolds(psion, 6);
            Assert.That(Psionics.TryCast(psion, "WGPsionicHarbour", null, null));
            Assert.That(SEntMan.HasComponent<WGPsionicHarbouredComponent>(friend));

            // A cryo pod keeps its bodies on a map where time stands still.
            hold = SEntMan.System<SharedMapSystem>().CreateMap();
            SEntMan.System<SharedMapSystem>().SetPaused(hold, true);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(friend, new EntityCoordinates(hold, default));
            SEntMan.System<WGPsionicFocusSystem>().End(mob);
        });
        await RunSeconds(1);
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetCoordinates(friend, map.GridCoords));
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGPsionicHarbouredComponent>(friend), Is.False, "They are still kept from dying.");
            SEntMan.DeleteEntity(hold);
        });
    }

    /// <summary>A Seam leads nowhere once the one who can open a Gate to it is gone. In a cryo pod they still can come back to it.</summary>
    [Test]
    public async Task ASeamClosesWithItsEsper()
    {
        var map = await CreateTestMap();
        EntityUid mob = default, seam = default;
        await Server.WaitAssertion(() =>
        {
            mob = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            Psionics.MakePsion(mob, 6, "WGPsionicFold");
            seam = SEntMan.System<WGPsionicFoldSystem>().PressSeam(mob);
            WGPsionicTrip.Warn(SEntMan, mob);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(seam), "Going to sleep closed it.");
            SEntMan.DeleteEntity(mob);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(seam), Is.False, "It stayed open for nobody."));
    }

    /// <summary>A thing in two places, one of them in the hand of somebody who is being written down, would be there for good in both.</summary>
    [Test]
    public async Task WhatIsPairedIsNeverTwoThings()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var friend = SEntMan.SpawnAttachedTo(Human, map.GridCoords.Offset(new Vector2(3f, 0f)));
            var mob = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            var bar = SEntMan.SpawnAttachedTo(Item, map.GridCoords);
            Assert.That(Hands.TryPickupAnyHand(mob, bar));
            var psion = Psionics.MakePsion(mob, 2, Hush)!.Value;
            Psionics.SetHolds(psion, 6);
            Assert.That(Psionics.TryCast(psion, "WGPsionicPair", null, map.GridCoords.Offset(new Vector2(3f, 0f))));
            var echo = SEntMan.GetComponent<WGPsionicPairedComponent>(bar).Other!.Value;

            var hold = SEntMan.System<SharedMapSystem>().CreateMap();
            SEntMan.System<SharedMapSystem>().SetPaused(hold, true);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(mob, new EntityCoordinates(hold, default));
            SEntMan.EventBus.RaiseLocalEvent(echo, new InteractHandEvent(friend, echo), true);
            Assert.That(Hands.EnumerateHeld(friend), Is.Empty, "It was taken out of a hand that is on its way to the other server.");
            Assert.That(Hands.IsHolding(mob, bar));
            SEntMan.DeleteEntity(hold);
        });
    }

    /// <summary>In the air a thing is neither held nor worn, and the way to the other server only looks through what is.</summary>
    [Test]
    public async Task WhatHangsInTheAirIsInTheirHandsOrOnTheFloor()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mob = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            var psion = Psionics.MakePsion(mob, 6, "WGPsionicKinesis")!.Value;
            var items = new List<EntityUid>();
            for (var i = 0; i < 3; i++)
            {
                items.Add(Raise(psion, map.GridCoords));
            }

            Assert.That(SEntMan.System<WGPsionicAfloatSystem>().Floating(mob), Is.EqualTo(items));
            WGPsionicTrip.Warn(SEntMan, mob);
            Assert.That(items.Count(item => Hands.IsHolding(mob, item)), Is.EqualTo(2), "Their hands were free.");
            Assert.That(items.Count(item => SEntMan.GetComponent<TransformComponent>(item).ParentUid == mob && !Hands.IsHolding(mob, item)), Is.Zero,
                "Something still hangs there unseen.");
            Assert.That(items.Any(item => SEntMan.HasComponent<WGPsionicFloatingComponent>(item)), Is.False);
        });
    }

    /// <summary>Whoever a player has shut out of their head stays out, in whichever body either of them comes back.</summary>
    [Test]
    public async Task ShutOutMeansTheirPlayerAndNotTheirBody()
    {
        var map = await CreateTestMap();
        var sessions = await Server.AddDummySessions(2);
        try
        {
            await Server.WaitAssertion(() =>
            {
                var minds = SEntMan.System<SharedMindSystem>();
                var first = Mind(minds, 0);
                var second = Mind(minds, 1);
                var (psion, other) = (Body(first, true), Body(second, false));
                var under = SEntMan.System<WGUndercurrentSystem>();
                Assert.That(Reach(psion, other), "Nothing was reached.");
                under.ShakeOff(other, true);
                Assert.That(Reach(psion, other), Is.False);
                Assert.That(Reach(Body(null, true), other), "Nobody else was shut out.");

                Assert.That(Reach(Body(first, true), other), Is.False, "An Esper who was shut out came back in another body.");
                Assert.That(Reach(Body(first, true), Body(second, false)), Is.False, "Somebody has to shut them out again in every body.");
            });
        }
        finally
        {
            await Server.RemoveAllDummySessions();
        }

        return;

        EntityUid Mind(SharedMindSystem minds, int player) => minds.CreateMind(sessions[player].UserId, $"player {player}").Owner;

        EntityUid Body(EntityUid? mind, bool psion)
        {
            var body = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            if (mind != null)
                SEntMan.System<SharedMindSystem>().TransferTo(mind.Value, body, ghostCheckOverride: true, createGhost: false);
            if (psion)
                Psionics.MakePsion(body);

            // A player is asked, on both sides of it.
            Agree(body);
            return body;
        }

        bool Reach(EntityUid psion, EntityUid other)
        {
            var ent = new Entity<WGPsionComponent>(psion, SEntMan.GetComponent<WGPsionComponent>(psion));
            return Psionics.TryCast(ent, "WGPsionicReach", other, null) && SEntMan.System<WGUndercurrentSystem>().IsReaching(psion, other);
        }
    }

    #region Scenes

    /// <summary>An Esper for every power there is, somebody to use it on, and it under way.</summary>
    private async Task<(List<Scene> Scenes, EntityUid There)> Begin()
    {
        var here = await CreateTestMap();
        var scenes = new List<Scene>();
        EntityUid there = default;
        await Server.WaitAssertion(() =>
        {
            foreach (var power in SProtoMan.EnumeratePrototypes<WGPsionicPowerPrototype>().OrderBy(power => power.ID))
            {
                if (!Pair.IsTestPrototype<WGPsionicPowerPrototype>(power.ID))
                    scenes.Add(new Scene { Power = power });
            }

            there = SEntMan.System<SharedMapSystem>().CreateMap(out var other);
            SEntMan.System<AtmosphereSystem>().SetMapAtmosphere(there, false, WolfmedIvDripTest.StationAir());
            for (var i = 0; i < scenes.Count; i++)
            {
                var scene = scenes[i];
                var floor = Floor(here.MapId, i, here.Tile.Tile);
                scene.There = new EntityCoordinates(Floor(other, i, here.Tile.Tile), 0.5f, 0.5f);
                scene.At = new EntityCoordinates(floor, 3.5f, 0.5f);
                scene.Target = SEntMan.SpawnAttachedTo(Human, scene.At);
                var mob = SEntMan.SpawnAttachedTo(Human, new EntityCoordinates(floor, 0.5f, 0.5f));
                scene.Psion = Psionics.MakePsion(mob, 6, scene.Power.Discipline ?? Hush)!.Value;
                if (!scene.Psion.Comp.Powers.Contains(scene.Power.ID))
                    Psionics.GrantKeystone(scene.Psion, scene.Power.ID);
                Prepare(scene);
            }
        });

        // A machine sees its power about a second later.
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            foreach (var scene in scenes)
            {
                Psionics.SetHolds(scene.Psion, 6);
                scene.Started = Start(scene);
            }

            Assert.That(scenes.Where(scene => !scene.Started && Needs.Contains(scene.Power.ID)).Select(scene => scene.Power.ID), Is.Empty,
                "These never began, with all they need.");
            TestContext.Out.WriteLine($"Nothing to use these on here: {string.Join(", ", scenes.Where(scene => !scene.Started).Select(scene => scene.Power.ID))}");
        });
        await RunTicksSync(5);
        return (scenes, there);
    }

    /// <summary>The powers that are set up in <see cref="Prepare"/> and <see cref="Start"/>. Any other is pointed at somebody, at the floor or at its Esper.</summary>
    private static readonly HashSet<string> Needs = new()
    {
        "WGPsionicAfloat", "WGPsionicGrip", "WGPsionicLance", "WGPsionicLull", "WGPsionicOverride", "WGPsionicPair",
        "WGPsionicPhantomHand", "WGPsionicReach", "WGPsionicSink", "WGPsionicStaunch", "WGPsionicVigil",
    };

    private void Prepare(Scene scene)
    {
        switch (scene.Power.ID)
        {
            case "WGPsionicOverride":
                scene.Thing = SEntMan.SpawnAttachedTo("ComputerCrewMonitoring", scene.At.Offset(new Vector2(1f, 0f)));
                SEntMan.GetComponent<ApcPowerReceiverComponent>(scene.Thing).NeedsPower = false;
                break;
            case "WGPsionicStaunch":
                SEntMan.System<WoundSystem>().CreateOrMergeWound(Part(scene.Target, BodyPartType.Arm), "SlashWound", 40);
                break;
            case "WGPsionicPhantomHand":
                SEntMan.System<WolfmedBodySystem>().TryDetachPart(Part(scene.Target, BodyPartType.Arm));
                break;
            case "WGPsionicReach":
                Agree(scene.Target);
                break;
        }
    }

    private bool Start(Scene scene)
    {
        var (psion, power) = (scene.Psion, scene.Power.ID);
        switch (power)
        {
            case "WGPsionicAfloat":
                scene.Thing = Raise(psion, scene.At);
                return SEntMan.HasComponent<WGPsionicFloatingComponent>(scene.Thing);
            case "WGPsionicGrip":
                SEntMan.System<SharedStunSystem>().TryKnockdown(scene.Target, TimeSpan.FromMinutes(1), true);
                return Psionics.TryCast(psion, power, scene.Target, scene.At);
            case "WGPsionicLance":
                return Psionics.TryCast(psion, power, null, scene.At);
            case "WGPsionicLull":
                return SEntMan.System<WGPsionicLullSystem>().Lull(scene.Target, TimeSpan.FromMinutes(5));
            case "WGPsionicOverride":
                return Psionics.TryCast(psion, power, scene.Thing, null);
            case "WGPsionicPair":
                scene.Thing = Give(psion, scene.At);
                return Psionics.TryCast(psion, power, null, scene.At);
            case "WGPsionicReach":
                if (!Psionics.TryCast(psion, power, scene.Target, null))
                    return false;
                var under = SEntMan.System<WGUndercurrentSystem>();
                under.Use(psion, WGUndercurrentKind.Tint, new WGUndercurrentPickMessage { Colour = Color.Red, Seconds = 9999f });
                under.Use(psion, WGUndercurrentKind.Thread, new WGUndercurrentPickMessage { Seconds = 9999f });
                return true;
            case "WGPsionicSink":
                var undertow = SEntMan.System<WGPsionicUndertowSystem>();
                return undertow.ToggleLook(psion) && undertow.TrySink(psion, out _);
            case "WGPsionicVigil":
                SEntMan.System<WGPsionicVigilSystem>().Keep(psion, scene.Target);
                return true;
            default:
                return Psionics.TryCast(psion, power, scene.Target, scene.At)
                       || Psionics.TryCast(psion, power, null, scene.At)
                       || Psionics.TryCast(psion, power, psion, null);
        }
    }

    /// <summary>A floor of its own for each scene, as some powers take hold of everything aboard.</summary>
    private EntityUid Floor(MapId map, int scene, Tile tile)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map);
        SEntMan.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, new Vector2(scene % 9, scene / 9) * Apart);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = -2; x <= 6; x++)
        {
            for (var y = -2; y <= 2; y++)
            {
                tiles.Add((new Vector2i(x, y), tile));
            }
        }

        maps.SetTiles(grid, tiles);
        return grid;
    }

    private EntityUid Give(EntityUid to, EntityCoordinates at)
    {
        var item = SEntMan.SpawnAttachedTo(Item, at);
        Assert.That(Hands.TryPickup(to, item, SEntMan.GetComponent<HandsComponent>(to).ActiveHand!, checkActionBlocker: false));
        return item;
    }

    private EntityUid Raise(Entity<WGPsionComponent> psion, EntityCoordinates at)
    {
        Psionics.SetHolds(psion, 6);
        var item = Give(psion, at);
        Assert.That(Psionics.TryCast(psion, "WGPsionicAfloat", null, null), "It didn't go up.");
        return item;
    }

    private EntityUid Part(EntityUid body, BodyPartType type)
    {
        return SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, type, symmetry: BodyPartSymmetry.Left).Single().Id;
    }

    private void Agree(EntityUid body)
    {
        var toggles = SEntMan.EnsureComponent<ConsentComponent>(body).ConsentSettings.Toggles;
        toggles[WGUndercurrentSystem.Gentle] = "on";
        toggles[WGUndercurrentSystem.AskFirst] = "off";
    }

    #endregion

    #region What is left

    private IEnumerable<Type> Ours(EntityUid uid)
    {
        return SEntMan.EntityExists(uid)
            ? SEntMan.GetComponents(uid).Select(comp => comp.GetType()).Where(type => type != typeof(WGPsionComponent) && Fates.ContainsKey(type))
            : Enumerable.Empty<Type>();
    }

    /// <summary>Whatever still holds on to somebody, or was never given back to them.</summary>
    private void Look(List<string> wrong, string who, EntityUid body)
    {
        foreach (var type in Ours(body))
        {
            if (Fates[type] == Fate.LetsGo)
                wrong.Add($"{who}: still has {type.Name}.");
        }

        foreach (var comp in new[] { typeof(WGPsionicReachComponent), typeof(WGPsionicWatchedOverComponent) })
        {
            if (SEntMan.HasComponent(body, comp))
                wrong.Add($"{who}: still has {comp.Name}.");
        }

        if (SEntMan.TryGetComponent<WGPsionicBearingComponent>(body, out var bearing) && bearing.Items.Count > 0)
            wrong.Add($"{who}: still has something in the air.");

        if (SEntMan.TryGetComponent<WGUndercurrentComponent>(body, out var under) && (under.Reaching.Count > 0 || under.TintUntil > SGameTiming.CurTime))
            wrong.Add($"{who}: somebody is still in their head.");

        if (SEntMan.TryGetComponent<VisibilityComponent>(body, out var seen) && seen.Layer != 1)
            wrong.Add($"{who}: is on layer {seen.Layer}, where hardly anybody sees them.");

        if (!SEntMan.GetComponent<FixturesComponent>(body).Fixtures.Values.Any(fixture => fixture.Hard && fixture.CollisionLayer != 0))
            wrong.Add($"{who}: has no body to walk into.");

        // What they can do is only looked up again when something says that it has changed.
        if (SEntMan.TryGetComponent<InputMoverComponent>(body, out var mover))
        {
            var could = mover.CanMove;
            if (SEntMan.System<ActionBlockerSystem>().UpdateCanMove(body, mover) != could)
                wrong.Add($"{who}: {(could ? "walks about though they can't" : "stands still though they could walk")}.");
        }

        var hands = SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, BodyPartType.Hand).Count();
        if (SEntMan.GetComponent<HandsComponent>(body).Hands.Count != hands)
            wrong.Add($"{who}: has {SEntMan.GetComponent<HandsComponent>(body).Hands.Count} hands and {hands} to hold with.");
    }

    private void Buttons(List<string> wrong, string who, EntityUid body)
    {
        foreach (var group in SEntMan.System<SharedActionsSystem>().GetActions(body).GroupBy(action => SEntMan.GetComponent<MetaDataComponent>(action.Id).EntityPrototype?.ID))
        {
            if (group.Count() > 1)
                wrong.Add($"{who}: has {group.Count()} of the button {group.Key}.");

            // A Barrier comes along, and so does having meant to borrow.
            var lit = group.Key switch
            {
                "WGActionPsionicBarrier" => SEntMan.HasComponent<WGPsionicBarrierComponent>(body),
                "WGActionPsionicOverdraw" => SEntMan.GetComponent<WGPsionComponent>(body).OverdrawArmed,
                _ => false,
            };
            if (group.Any(action => action.Comp.Toggled) != lit)
                wrong.Add($"{who}: {group.Key} is {(lit ? "dark" : "still lit")}.");
        }
    }

    /// <summary>What an Esper who isn't there any more has left in the world.</summary>
    private List<string> Left<T>(List<EntityUid> gone, Func<T, EntityUid?> whose) where T : IComponent
    {
        var left = new List<string>();
        var query = SEntMan.AllEntityQueryEnumerator<T>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (whose(comp) is { } psion && gone.Contains(psion))
                left.Add($"{SEntMan.ToPrettyString(uid)} is still there, and its Esper isn't.");
        }

        return left;
    }

    /// <summary>All that somebody is, as an Esper.</summary>
    private List<string> Describe(EntityUid body)
    {
        var psion = SEntMan.GetComponent<WGPsionComponent>(body);
        var row = WGPsionicPersistenceSystem.Snapshot(1, psion);
        var all = new List<string>
        {
            $"level {row.Rank} {row.PrimaryDiscipline} {row.SecondaryDiscipline} {psion.PrimaryDepth} {psion.SecondaryDepth}",
            $"keystones {row.Keystones}",
            $"practice {row.Practice}",
            $"affinity {row.Affinity}",
            $"colour {row.Colour}",
            $"astral {row.Astral}",
            $"focus {psion.Holds}",
            $"burn {psion.Strain}",
            $"powers {string.Join(' ', psion.Powers)}",
            $"dormant {SEntMan.HasComponent<WGDormantAugmentsComponent>(body)}",
        };
        var alerts = SEntMan.System<AlertsSystem>();
        all.AddRange(SProtoMan.EnumeratePrototypes<AlertPrototype>()
            .Where(alert => alert.ID.StartsWith("WGPsionic") && alerts.IsShowingAlert(body, alert.ID)).Select(alert => $"alert {alert.ID}"));
        all.AddRange(SEntMan.System<SharedActionsSystem>().GetActions(body).Select(action => $"button {SEntMan.GetComponent<MetaDataComponent>(action.Id).EntityPrototype?.ID}"));
        return all;
    }

    #endregion
}
