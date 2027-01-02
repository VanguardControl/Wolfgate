#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Content.Client.Gameplay;
using Content.IntegrationTests.Pair;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Robust.Client.State;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.Reconnect;

/// <summary>A client makes its systems anew for each connection and has to let go of the old ones.</summary>
[TestFixture]
public sealed class OldSystemsTest
{
    [Test]
    public async Task AClosedConnectionIsLetGo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, DummyTicker = false });
        var (server, client) = (pair.Server, pair.Client);
        Assert.That(pair.Player?.AttachedEntity, Is.Not.Null, "the player isn't in the round");
        await server.WaitPost(() => server.System<ChatSystem>().TrySendInGameICMessage(pair.Player!.AttachedEntity!.Value, "Back in a minute.", InGameICChatType.Speak, false));
        await pair.RunTicksSync(5);
        var old = Systems(pair);

        var net = client.ResolveDependency<IClientNetManager>();
        await client.WaitPost(() => net.ClientDisconnect("a test of reconnecting"));
        await pair.RunTicksSync(5);
        await Task.WhenAll(client.WaitIdleAsync(), server.WaitIdleAsync());
        client.SetConnectTarget(server);
        await client.WaitPost(() => net.ClientConnect(null!, 0, null!));
        var states = client.ResolveDependency<IStateManager>();
        for (var i = 0; i < 60 && states.CurrentState is not GameplayState; i++)
        {
            await pair.RunTicksSync(5);
        }

        await Task.WhenAll(client.WaitIdleAsync(), server.WaitIdleAsync());
        Assert.That(states.CurrentState, Is.InstanceOf<GameplayState>(), "the player didn't come back into the round");
        // The engine itself keeps every sprite a client has made.
        await pair.LetSpritesGo();

        var left = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            GC.Collect();
            left = old.Where(one => one.System.IsAlive).Select(one => one.Name).ToList();
            if (left.Count == 0)
                break;

            await pair.RunSeconds(1);
        }

        Assert.That(string.Join(", ", left), Is.Empty,
            "Something outlives a connection and holds its systems. Look for OnValueChanged where Subs.CVar would do, and for an overlay that Shutdown() leaves up.");
        await pair.CleanReturnAsync();
    }

    // Apart from the test, so that nothing on its stack holds a system.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<(string Name, WeakReference System)> Systems(TestPair pair)
    {
        var systems = pair.Client.EntMan.EntitySysManager;
        return systems.GetEntitySystemTypes().Select(type => (type.Name, new WeakReference(systems.GetEntitySystem(type)))).ToList();
    }
}
