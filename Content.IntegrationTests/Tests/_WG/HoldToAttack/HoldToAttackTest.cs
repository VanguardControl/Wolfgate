#nullable enable
using System.Numerics;
using System.Reflection;
using Content.Client._WG.HoldToAttack;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._WG.HoldToAttack;
using Content.Shared.CombatMode;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using ClientGunSystem = Content.Client.Weapons.Ranged.Systems.GunSystem;
using ClientMeleeSystem = Content.Client.Weapons.Melee.MeleeWeaponSystem;

namespace Content.IntegrationTests.Tests._WG.HoldToAttack;

/// <summary>
/// The attack button held down on a real client: with the option on a rifle and a crowbar keep going at their own
/// rate, and a weapon that needs a press for every shot fires once.
/// </summary>
[TestFixture]
[TestOf(typeof(WGHoldToAttackSystem))]
public sealed class HoldToAttackTest : InteractionTest
{
    private const string Rifle = "WeaponRifleNovaliteC1";
    private const string Crowbar = "Crowbar";
    private const string DeliberateRifle = "WGHoldTestDeliberateRifle";

    protected override string PlayerPrototype => "WGHoldTestMob";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGHoldTestMob
  parent: InteractionTestMob
  components:
  - type: CombatMode

- type: entity
  id: WGHoldTestDeliberateRifle
  parent: WeaponRifleNovaliteC1
  components:
  - type: WGDeliberateAttack
";

    [Test]
    public async Task HeldButtonRepeatsOnlyWithTheOption()
    {
        await AimBesideThePlayer(true);
        try
        {
            // Five shots a second for two seconds.
            var rifle = await Arm(Rifle);
            Assert.That(await Hold(rifle, 2f, Shots), Is.InRange(1, 6), "A held rifle fired at its full rate with the option off.");
            await SetOption(true);
            Assert.That(await Hold(rifle, 2f, Shots), Is.InRange(7, 12), "A held rifle did not fire at its own rate.");

            // One swing a second.
            var crowbar = await Arm(Crowbar);
            Assert.That(await Hold(crowbar, 3.5f, Swings), Is.InRange(3, 4), "A held crowbar did not swing at its own rate.");
            await SetOption(false);
            Assert.That(await Hold(crowbar, 3.5f, Swings), Is.EqualTo(1), "A held crowbar kept swinging with the option off.");

            await SetOption(true);
            var deliberate = await Arm(DeliberateRifle);
            Assert.That(await Hold(deliberate, 2f, Shots), Is.EqualTo(1), "A weapon that needs a press for every shot repeated.");
            Assert.That(await Hold(deliberate, 0.5f, Shots), Is.EqualTo(1), "A second press did not fire it again.");
        }
        finally
        {
            await SetOption(false);
            await AimBesideThePlayer(false);
        }
    }

    [TestCase("WeaponLauncherChinaLake")]
    [TestCase("LauncherSyringe")]
    [TestCase("LauncherCreamPie")]
    [TestCase("WeaponStaffHealing")]
    [TestCase("WeaponHeavyPulseCannon")]
    [TestCase("HeavyMechRPG")]
    [TestCase("MediumMechTOW")]
    [TestCase("WeaponMechSpecialMousetrapMortar")]
    [TestCase("ModsuitDeviceResinMister")]
    [TestCase("ModsuitDeviceTether")]
    [TestCase("GunAttachmentRKR40")]
    [TestCase("VehicleSPPAPCFlareLauncher")]
    public async Task NeedsAPressForEveryShot(string id)
    {
        await Server.WaitAssertion(() =>
            Assert.That(ProtoMan.Index<EntityPrototype>(id).HasComp<WGDeliberateAttackComponent>(Factory), Is.True));
    }

    private async Task<EntityUid> Arm(string id)
    {
        EntityUid weapon = default;
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(SPlayer, true);
            if (HandSys.GetActiveItem(SPlayer) is { } old)
                SEntMan.DeleteEntity(old);

            weapon = SEntMan.SpawnAttachedTo(id, SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, weapon), $"{id} was not picked up.");

            // A rifle spawns with its bolt open and only clicks until it is closed.
            if (SEntMan.TryGetComponent<ChamberMagazineAmmoProviderComponent>(weapon, out var chamber))
                SEntMan.System<SharedGunSystem>().SetBoltClosed(weapon, chamber, true);
        });

        // A weapon just picked up is on cooldown.
        await RunSeconds(1.5f);
        return weapon;
    }

    /// <summary>Holds the attack button and counts what the weapon did on the server.</summary>
    private async Task<int> Hold(EntityUid weapon, float seconds, Func<EntityUid, int, int> count)
    {
        var total = 0;
        await Server.WaitPost(() => count(weapon, -1));
        await SetKey(EngineKeyFunctions.Use, BoundKeyState.Down, TargetCoords, NetEntity.Invalid);
        for (var i = 0; i < seconds * STiming.TickRate; i++)
        {
            await RunTicks(1);
            await Server.WaitPost(() => total = count(weapon, total));
        }

        await SetKey(EngineKeyFunctions.Use, BoundKeyState.Up, TargetCoords, NetEntity.Invalid);
        await RunSeconds(1.5f);
        return total;
    }

    private int _rounds;
    private TimeSpan _nextAttack;

    /// <summary>Rounds that have left the gun; a total of -1 starts the count.</summary>
    private int Shots(EntityUid gun, int total)
    {
        var ev = new GetAmmoCountEvent();
        SEntMan.EventBus.RaiseLocalEvent(gun, ref ev);
        if (total < 0)
            _rounds = ev.Count;

        return _rounds - ev.Count;
    }

    /// <summary>Times the weapon went on cooldown; a total of -1 starts the count.</summary>
    private int Swings(EntityUid weapon, int total)
    {
        var next = SEntMan.GetComponent<MeleeWeaponComponent>(weapon).NextAttack;
        if (total >= 0 && next != _nextAttack)
            total++;

        _nextAttack = next;
        return Math.Max(total, 0);
    }

    private async Task SetOption(bool on)
    {
        await Client.WaitPost(() => Client.CfgMan.SetCVar(WGHoldToAttackCVars.Enabled, on));
    }

    /// <summary>
    /// The test client has no mouse, and the weapon systems send nothing without a point under it. This puts it on
    /// the empty floor beside the player, or takes it off again.
    /// </summary>
    private async Task AimBesideThePlayer(bool on)
    {
        await Client.WaitPost(() =>
        {
            var eye = Client.ResolveDependency<IEyeManager>();
            if (on)
            {
                var aimed = DispatchProxy.Create<IEyeManager, AimedEye>();
                var proxy = (AimedEye) (object) aimed;
                proxy.Inner = eye;
                proxy.Aim = () => CEntMan.System<SharedTransformSystem>().GetMapCoordinates(CPlayer).Offset(new Vector2(1f, 0f));
                eye = aimed;
            }

            foreach (var system in new object[] { CEntMan.System<ClientGunSystem>(), CEntMan.System<ClientMeleeSystem>() })
            {
                var field = system.GetType().GetField("_eyeManager", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(field, Is.Not.Null, $"{system.GetType().Name} has no eye manager to aim with.");
                field!.SetValue(system, eye);
            }
        });
    }

    /// <summary>An eye manager whose mouse is always over <see cref="Aim"/>.</summary>
    [Robust.Shared.Analyzers.Virtual]
    public class AimedEye : DispatchProxy
    {
        public IEyeManager Inner = default!;
        public Func<MapCoordinates> Aim = default!;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            return method!.Name == nameof(IEyeManager.PixelToMap) ? Aim() : method.Invoke(Inner, args);
        }
    }
}
