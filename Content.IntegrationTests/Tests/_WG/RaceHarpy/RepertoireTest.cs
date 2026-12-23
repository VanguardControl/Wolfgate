#nullable enable
using System.Linq;
using Content.Server._WG.RaceHarpy.Repertoire;
using Content.Shared._WG.RaceHarpy;
using Content.Shared._WG.RaceHarpy.Repertoire;
using Content.Shared.Speech.Muting;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceHarpy;

/// <summary>A Harpy learns sounds from an allowed list, holds only so many, and makes them no more often than it may.</summary>
[TestFixture]
[TestOf(typeof(WGRepertoireSystem))]
public sealed class RepertoireTest
{
    private const string Quick = "WGTestHarpyQuickEar";

    private static readonly ProtoId<WGMimicSoundPrototype> Bell = "WGMimicBell";
    private static readonly ProtoId<WGMimicSoundPrototype> Vending = "WGMimicVending";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHarpy
  id: WGTestHarpyQuickEar
  components:
  - type: WGRepertoire
    slots: 2
    listenTime: 0.5
    cooldown: 1
";

    [Test]
    public async Task OnlyHarmlessThingsCanBeLearned()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var repertoire = entMan.System<WGRepertoireSystem>();

        await server.WaitAssertion(() =>
        {
            Assert.That(Sound("DeskBell"), Is.EqualTo(Bell));
            Assert.That(Sound("VendingMachineCola"), Is.EqualTo(Vending), "a kind of vending machine is no vending machine");
            foreach (var id in new[] { "WeaponPistolMk58", "GrenadeFlashBang", "AirAlarm", "FireAlarm", "MobHuman" })
            {
                Assert.That(Sound(id), Is.Null, $"{id} can be learned");
            }

            server.CfgMan.SetCVar(WGHarpyCVars.BlockedSounds, "WGMimicCow, WGMimicBell");
            Assert.That(Sound("DeskBell"), Is.Null, "an admin can't take a sound off the list");
            server.CfgMan.SetCVar(WGHarpyCVars.BlockedSounds, string.Empty);
        });

        await pair.CleanReturnAsync();

        ProtoId<WGMimicSoundPrototype>? Sound(string prototype)
        {
            var uid = HarpyTestKit.Place(entMan, grid, prototype, 0, 0);
            var sound = repertoire.SoundOf(uid);
            entMan.DeleteEntity(uid);
            return sound;
        }
    }

    [Test]
    public async Task ListensHoldsAndMakesThem()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var repertoire = entMan.System<WGRepertoireSystem>();

        EntityUid harpy = default, bell = default, vending = default, horn = default;
        await server.WaitAssertion(() =>
        {
            HarpyTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, HarpyTestKit.IndoorTile);
            harpy = HarpyTestKit.PlaceBody(entMan, grid, Quick, 1, 1);
            bell = HarpyTestKit.Place(entMan, grid, "DeskBell", 1, 2);
            vending = HarpyTestKit.Place(entMan, grid, "VendingMachineCola", 2, 1);
            horn = HarpyTestKit.Place(entMan, grid, "BikeHorn", 1, 0);
            var far = HarpyTestKit.Place(entMan, grid, "BikeHorn", 4, 4);
            server.PlayerMan.SetAttachedEntity(pair.Player!, harpy);

            Assert.That(repertoire.TryListen(Harpy(), far), Is.False, "it learned from across the room");
            Assert.That(repertoire.TryMake(Harpy(), Bell), Is.False, "it made a sound it never learned");
            Assert.That(repertoire.TryListen(Harpy(), bell), Is.True);
            Assert.That(repertoire.Learned(harpy), Is.Empty, "it learned at once");
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(repertoire.Learned(harpy).Single(), Is.EqualTo(Bell));
            Assert.That(repertoire.TryListen(Harpy(), bell), Is.False, "it learned the same sound twice");
            Assert.That(repertoire.TryListen(Harpy(), vending), Is.True);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(repertoire.Learned(harpy), Has.Count.EqualTo(2));
            Assert.That(repertoire.TryListen(Harpy(), horn), Is.False, "it holds more than it has room for");
            repertoire.Forget(harpy, Vending);
            Assert.That(repertoire.TryListen(Harpy(), horn), Is.True, "forgetting made no room");

            Assert.That(repertoire.TryMake(Harpy(), Bell), Is.True);
            Assert.That(repertoire.TryMake(Harpy(), Bell), Is.False, "there is no wait between sounds");
            Assert.That(repertoire.TryMake(Harpy(), Vending), Is.False, "it made a sound it forgot");
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<MutedComponent>(harpy);
            Assert.That(repertoire.TryMake(Harpy(), Bell), Is.False, "a mute made a sound");
            entMan.RemoveComponent<MutedComponent>(harpy);
            Assert.That(repertoire.TryMake(Harpy(), Bell), Is.True, "a sound that was refused still cost a wait");
        });

        await pair.CleanReturnAsync();

        Entity<WGRepertoireComponent> Harpy() => (harpy, entMan.GetComponent<WGRepertoireComponent>(harpy));
    }
}