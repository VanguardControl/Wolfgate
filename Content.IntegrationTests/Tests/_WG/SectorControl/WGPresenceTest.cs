using System.Threading.Tasks;
using Content.Server.Afk;
using Content.Server._WG.SectorControl.Systems;
using Content.Shared._Mono.FireControl;
using Content.Shared._WG.Cockpit;
using Content.Shared._WG.SectorControl;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.SectorControl;

/// <summary>Using a window keeps a player from counting as away, without touching the game's own clock.</summary>
[TestFixture]
[TestOf(typeof(WGPresenceSystem))]
public sealed class WGPresenceTest
{
    [Test]
    public async Task UsingAWindowIsActivity()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var presence = server.System<WGPresenceSystem>();
        var afk = server.ResolveDependency<IAfkManager>();
        var player = pair.Player!;
        EntityUid gunner = default;
        await server.WaitPost(() =>
        {
            gunner = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(player, gunner);
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(SectorControlCVars.CaptureIdleSeconds.DefaultValue, Is.EqualTo(300f));
            var before = afk.WGIdleTime(player)!.Value;
            Assert.That(before, Is.GreaterThan(TimeSpan.Zero));
            Assert.That(presence.Idle(player)!.Value, Is.GreaterThanOrEqualTo(before), "Precondition: nothing was used yet.");

            Use();
            Assert.That(presence.Idle(player)!.Value, Is.LessThan(before), "A gunner at the console counts as away.");
            Assert.That(afk.WGIdleTime(player)!.Value, Is.GreaterThanOrEqualTo(before), "The game's own clock was reset.");
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            // The cockpit's crew page sends this by itself.
            var before = presence.Idle(player)!.Value;
            Use();
            em.EventBus.RaiseEvent(EventSource.Local, new WGCockpitCrewWatchMessage { Actor = gunner });
            Assert.That(presence.Idle(player)!.Value, Is.GreaterThanOrEqualTo(before), "A message the window sends by itself counted as activity.");
        });

        await pair.CleanReturnAsync();

        void Use()
        {
            var used = new BoundUserInterfaceMessageReceivedEvent(gunner, gunner, FireControlConsoleUiKey.Key);
            em.EventBus.RaiseEvent(EventSource.Local, ref used);
        }
    }
}
