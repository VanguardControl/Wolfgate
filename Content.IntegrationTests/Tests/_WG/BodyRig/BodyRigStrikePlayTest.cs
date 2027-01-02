using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.MeleeCombat;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.Actions;
using Content.Shared.CombatMode;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>A body deals the blows of its wearer with its own animations, and nothing of the fight waits for them.</summary>
[TestOf(typeof(ClientBodyRigSystem))]
public sealed class BodyRigStrikePlayTest : InteractionTest
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int Count = 4;
    private const int Rear = 0;

    protected override string PlayerPrototype => "MobHuman";

    private static readonly int Swing = BodyRigData.StrikeOf(-1, BodyRigBlow.Swing, BodyRigAttack.Any);
    private static readonly int Back = BodyRigData.StrikeOf(-1, BodyRigBlow.SwingBack, BodyRigAttack.Any);
    private static readonly int Windup = BodyRigData.StrikeOf(-1, BodyRigBlow.Windup, BodyRigAttack.Any);
    private static readonly int Release = BodyRigData.StrikeOf(-1, BodyRigBlow.Release, BodyRigAttack.Slash);

    private ClientBodyRigSystem _bodies = default!;
    private EntityUid _weapon;

    [TearDown]
    public async Task MakeFramesInTime()
    {
        await Client.WaitPost(() => Client.CfgMan.SetCVar(BodyRigCVars.FramesAhead, false));
    }

    private async Task Wear(bool strikes = true)
    {
        _bodies = CEntMan.System<ClientBodyRigSystem>();
        await Client.WaitPost(() => Client.CfgMan.SetCVar(BodyRigCVars.FramesAhead, true));
        BodyRigData rig = default!;
        await Client.WaitPost(() => rig = _bodies.Template("Human", Sex.Male)!.Clone());
        var head = rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Head);
        rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Rear Up", Play = BodyRigPlay.Hold, Frames = Frames(120) });
        rig.Animations.Add(new BodyRigAnimation { Frames = Frames(100) });
        foreach (var (blow, attack) in new[]
                 {
                     (BodyRigBlow.Swing, BodyRigAttack.Any), (BodyRigBlow.SwingBack, BodyRigAttack.Any), (BodyRigBlow.Windup, BodyRigAttack.Any), (BodyRigBlow.Release, BodyRigAttack.Slash),
                 })
        {
            if (strikes)
                rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Strike, Blow = blow, Attack = attack, Frames = Frames(80) });
        }

        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        var hash = ServerBodyRigSystem.Hash(rig);
        await Client.WaitPost(() => _bodies.Remember(hash, rig));
        await Server.WaitPost(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.BodyRig = hash;
            SEntMan.Dirty(SPlayer, humanoid);
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(SPlayer, hash, rig);
        });
        await AddGravity();
        await AddAtmosphere();
        await RunTicks(20);
        await Client.WaitAssertion(() => Assert.That(_bodies.IsWorn(CPlayer), Is.True, "It is worn."));

        List<BodyRigFrame> Frames(int time)
        {
            return Enumerable.Range(1, Count).Select(x => new BodyRigFrame { Time = time, Parts = { new BodyRigFramePart { Part = head, X = new[] { x, x, x, x } } } }).ToList();
        }
    }

    /// <summary>Has the player fight with a weapon, once all that may be shown is made.</summary>
    private async Task Arm(string prototype)
    {
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(SPlayer, true);
            if (SEntMan.EntityExists(_weapon))
                SEntMan.DeleteEntity(_weapon);

            _weapon = SEntMan.SpawnAttachedTo(prototype, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(SPlayer, _weapon, checkActionBlocker: false, animate: false), Is.True, "It is held.");
        });
        await RunSeconds(2);
        // Another thread makes them, which doesn't go by ticks.
        var left = 1;
        for (var i = 0; i < 1000 && left > 0; i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() => left = FramesLeft());
            await Task.Delay(5);
        }

        Assert.That(left, Is.Zero, "All that may be shown is made.");
    }

    private int FramesLeft()
    {
        return ((IEnumerable<Content.Client._WG.BodyRig.BodyRigPosed>) typeof(ClientBodyRigSystem).GetMethod("Ahead", Private)!
            .Invoke(_bodies, new[] { CPlayer, ((IDictionary) typeof(ClientBodyRigSystem).GetField("_worn", Private)!.GetValue(_bodies)!)[CPlayer]! })!).Count(posed => posed.Body == null);
    }

    private (BodyRigTrigger Trigger, int Number, int Index)? Shown => _bodies.PoseOf(CPlayer) is { } posed ? (posed.Trigger, posed.Number, posed.Index) : null;

    private async Task<List<(BodyRigTrigger Trigger, int Number, int Index)?>> Watch(int ticks)
    {
        var seen = new List<(BodyRigTrigger Trigger, int Number, int Index)?>();
        for (var i = 0; i < ticks; i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() =>
            {
                if (seen.Count == 0 || seen[^1] != Shown)
                    seen.Add(Shown);
            });
        }

        return seen;
    }

    private static List<(BodyRigTrigger, int, int)?> All(int strike)
    {
        return Enumerable.Range(0, Count).Select(i => ((BodyRigTrigger, int, int)?) (BodyRigTrigger.Strike, strike, i)).ToList();
    }

    /// <summary>A light blow at the air, as a click there makes one.</summary>
    private async Task Strike()
    {
        await Client.WaitPost(() =>
        {
            var weapon = CEntMan.GetEntity(SEntMan.GetNetEntity(_weapon));
            CEntMan.RaisePredictiveEvent(new StopAttackEvent(CEntMan.GetNetEntity(weapon)));
            var at = CEntMan.GetComponent<TransformComponent>(CPlayer).Coordinates.Offset(new Vector2(1, 0));
            CEntMan.RaisePredictiveEvent(new LightAttackEvent(null, CEntMan.GetNetEntity(weapon), CEntMan.GetNetCoordinates(at)));
        });
    }

    /// <summary>Whether the last blow has a ghost of the weapon beside it.</summary>
    private bool HasGhost()
    {
        return !CEntMan.System<WGMeleeEffectsSystem>().Active[^1].SwungByBody;
    }

    /// <summary>Light blows are swung one way and back, whole each, begin as they land, and end by themselves.</summary>
    [Test]
    public async Task LightBlowsTakeTurns()
    {
        await Wear();
        await Arm("Claymore");
        foreach (var strike in new[] { Swing, Back, Swing })
        {
            await Strike();
            var seen = await Watch(3);
            Assert.That(seen[^1]?.Number, Is.EqualTo(strike), $"It strikes at once: {string.Join(", ", seen)}.");
            await Client.WaitAssertion(() =>
            {
                Assert.That(_bodies.IsStriking(CPlayer), Is.True, "It says so.");
                Assert.That(HasGhost(), Is.False, "One sword is enough.");
            });
            var rest = await Watch(45);
            seen.AddRange(rest[0] == seen[^1] ? rest.Skip(1) : rest);
            Assert.That(seen.Where(shown => shown != null), Is.EqualTo(All(strike)), "It shows all of it.");
            Assert.That(seen[^1], Is.Null, "And stands again.");
            // Until the weapon is ready again.
            await RunSeconds(1);
        }

        // After a while it starts over.
        await RunSeconds(4);
        await Strike();
        Assert.That((await Watch(3))[^1]?.Number, Is.EqualTo(Swing), "It starts over.");
    }

    /// <summary>A heavy blow is wound up for as long as that takes and let go as it lands, with nothing else in between.</summary>
    [Test]
    public async Task HeavyBlowsAreWoundUp()
    {
        await Wear();
        await Arm("Claymore");
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new WGHeavyWindupStartEvent(CEntMan.GetNetEntity(CEntMan.GetEntity(SEntMan.GetNetEntity(_weapon))))));
        var seen = await Watch(100);
        Assert.That(seen.SkipWhile(shown => shown == null).TakeWhile(shown => shown != null), Is.EqualTo(All(Windup).Concat(All(Release))), $"It shows: {string.Join(", ", seen)}.");
        Assert.That(seen[^1], Is.Null, "And stands again.");
    }

    /// <summary>What a body has no strike for is drawn as for any body: small weapons, and a body without any.</summary>
    [Test]
    [TestCase("CombatKnife", true)]
    [TestCase("Claymore", false)]
    public async Task OtherBlowsAreTheGames(string prototype, bool strikes)
    {
        await Wear(strikes);
        await Arm(prototype);
        await Strike();
        Assert.That((await Watch(10)).Where(shown => shown != null), Is.Empty, "It stands.");
        await Client.WaitAssertion(() => Assert.That(_bodies.IsStriking(CPlayer), Is.False, "It has nothing for that."));
    }

    /// <summary>A strike ends where its wearer goes to a pose, isn't shown on the way there, and goes over a walk.</summary>
    [Test]
    public async Task StrikesHoldNothingUp()
    {
        await Wear();
        await Arm("Claymore");
        await Strike();
        await Watch(3);
        await Press();
        var seen = await Watch(6);
        Assert.That(seen[^1]?.Trigger, Is.EqualTo(BodyRigTrigger.Pose), $"It rears up at once: {string.Join(", ", seen)}.");
        await RunSeconds(1.5f);
        await Strike();
        Assert.That((await Watch(20)).Select(shown => shown?.Trigger), Is.All.EqualTo(BodyRigTrigger.Pose), "That pose has no strikes.");
        await Press();
        await RunSeconds(1.5f);

        for (var x = 1; x <= 20; x++)
        {
            await SetTile(Plating, new NetCoordinates(PlayerCoords.NetEntity, PlayerCoords.Position + new Vector2(x, 0)), MapData.Grid);
        }

        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await RunTicks(20);
        var start = CEntMan.GetComponent<TransformComponent>(CPlayer).LocalPosition.X;
        await Strike();
        seen = await Watch(40);
        Assert.That(seen.Any(shown => shown?.Trigger == BodyRigTrigger.Strike), Is.True, "It strikes on the move.");
        Assert.That(seen[^1]?.Trigger, Is.EqualTo(BodyRigTrigger.Walk), "And walks on.");
        Assert.That(CEntMan.GetComponent<TransformComponent>(CPlayer).LocalPosition.X - start, Is.GreaterThan(1), "It never stopped.");
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);

        async Task Press()
        {
            await Client.WaitPost(() =>
            {
                var action = CEntMan.GetComponent<BodyRigPosesComponent>(CPlayer).Actions[Rear];
                CEntMan.RaisePredictiveEvent(new RequestPerformActionEvent(CEntMan.GetNetEntity(action)));
            });
        }
    }

    /// <summary>The body changes nothing of a blow: its reach, its damage and when the next may come are the weapon's.</summary>
    [Test]
    public async Task BlowsAreTheWeapons()
    {
        await Wear(false);
        await Arm("Claymore");
        var plain = await Blow();
        await Wear();
        await Arm("Claymore");
        Assert.That(await Blow(), Is.EqualTo(plain));

        async Task<(double Wait, float Range)> Blow()
        {
            await Strike();
            var before = STiming.CurTime;
            await RunTicks(5);
            var weapon = SEntMan.GetComponent<MeleeWeaponComponent>(_weapon);
            Assert.That(weapon.NextAttack, Is.GreaterThan(before), "It struck.");
            var wait = 1 / SEntMan.System<SharedMeleeWeaponSystem>().GetAttackRate(_weapon, SPlayer, weapon);
            return (wait, SEntMan.System<WGMeleeCombatSystem>().SwingRange(SPlayer, _weapon, weapon.Range));
        }
    }

    /// <summary>Taking up a long weapon puts its strikes next in line after the walk, and there is nothing left to make when the first blow falls.</summary>
    [Test]
    public async Task StrikesAreMadeAheadOnceArmed()
    {
        await Wear();
        await Arm("Claymore");
        await Client.WaitAssertion(() =>
        {
            var worn = ((IDictionary) typeof(ClientBodyRigSystem).GetField("_worn", Private)!.GetValue(_bodies)!)[CPlayer];
            var ahead = ((IEnumerable<Content.Client._WG.BodyRig.BodyRigPosed>) typeof(ClientBodyRigSystem).GetMethod("Ahead", Private)!.Invoke(_bodies, new[] { CPlayer, worn! })!).ToList();
            Assert.That(ahead, Is.Unique, "Each once.");
            Assert.That(ahead.Skip(Count).Take(Count * 4).Select(posed => (posed.Trigger, posed.Number)).Distinct(), Is.EqualTo(new[]
            {
                (BodyRigTrigger.Strike, Swing), (BodyRigTrigger.Strike, Back), (BodyRigTrigger.Strike, Windup), (BodyRigTrigger.Strike, Release),
            }));
            Assert.That(ahead, Has.All.Matches<Content.Client._WG.BodyRig.BodyRigPosed>(posed => posed.Body != null), "All are here.");
        });
    }
}
