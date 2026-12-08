#nullable enable
using System.Linq;
using Content.Shared.Radio.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.BuiltInRadio;

/// <summary>Shortband is part of every headset and synthetic radio, keys or not.</summary>
[TestFixture]
public sealed class BuiltInRadioTest
{
    private const string Shortband = "Traffic";

    [Test]
    public async Task EveryHeadsetHasShortband()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var (proto, _) in pair.GetPrototypesWithComponent<HeadsetComponent>())
                {
                    Assert.That(proto.TryComp<EncryptionKeyHolderComponent>(out var holder, server.EntMan.ComponentFactory)
                        && holder.WgBuiltInChannels.Any(c => c.Id == Shortband), $"{proto.ID} has no built-in shortband.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShortbandSurvivesKeyRemoval()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var headset = server.EntMan.SpawnEntity("ClothingHeadsetGrey", map.GridCoords);
            var holder = server.EntMan.GetComponent<EncryptionKeyHolderComponent>(headset);
            Assert.That(holder.Channels, Is.EquivalentTo(new[] { "Common", Shortband }));
            Assert.That(holder.DefaultChannel, Is.EqualTo("Common"));

            server.System<SharedContainerSystem>().CleanContainer(holder.KeyContainer);
            Assert.That(holder.Channels, Is.EquivalentTo(new[] { Shortband }));
            Assert.That(server.EntMan.GetComponent<ActiveRadioComponent>(headset).Channels.Any(c => c.Id == Shortband),
                "A keyless headset stopped listening on shortband.");
            server.EntMan.DeleteEntity(headset);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SyntheticsHaveShortband()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var ipc = server.EntMan.SpawnEntity("MobIPC", map.GridCoords);
            Assert.That(server.EntMan.GetComponent<IntrinsicRadioTransmitterComponent>(ipc).Channels.Any(c => c.Id == Shortband),
                "It can't speak on shortband.");
            Assert.That(server.EntMan.GetComponent<ActiveRadioComponent>(ipc).Channels.Any(c => c.Id == Shortband),
                "It can't hear shortband.");
            server.EntMan.DeleteEntity(ipc);
        });

        await pair.CleanReturnAsync();
    }
}
