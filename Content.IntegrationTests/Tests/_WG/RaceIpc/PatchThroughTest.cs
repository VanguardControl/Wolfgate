#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceIpc;
using Content.Server.Chat.Systems;
using Content.Server.Radio;
using Content.Server.Radio.EntitySystems;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Speech.Muting;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceIpc;

/// <summary>
/// An IPC puts someone who agreed on the radio: their spoken words go out marked, replies are played, and keys, jammers
/// and standing still all count.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPatchThroughSystem))]
public sealed class PatchThroughTest : WolfmedGameTest
{
    private const string Alert = "WGIpcPatchOffer";
    private static readonly ProtoId<RadioChannelPrototype> Shortband = "Traffic";

    public override PoolSettings PoolSettings => PsDisconnected;

    private Entity<WGPatchThroughComponent> _ipc;
    private EntityUid _guest;
    private EntityUid _other;

    private WGPatchProbeSystem Probe => SEntMan.System<WGPatchProbeSystem>();

    [Test]
    public async Task RelaysWordsAndReplies()
    {
        await SpawnThree();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<WGPatchThroughSystem>().TryOffer(_ipc, _guest, Shortband), Is.True);
            Say("nobody agreed to this");
            Assert.That(Probe.Heard, Is.Empty, "relayed without a yes.");

            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept(_guest, Alert), Is.True);
            Assert.That(_ipc.Comp.Line, Is.Not.Null);
            Assert.That(Probe.Heard, Has.Count.EqualTo(1), "the channel wasn't told.");

            Probe.Heard.Clear();
            Say("we need a tow");
            Assert.That(Probe.Heard, Has.Count.EqualTo(1));
            Assert.That(Probe.Heard[0], Does.Contain("need a tow").And.Contain("(through "));

            Probe.Heard.Clear();
            Say("keep this between us", InGameICChatType.Whisper);
            Assert.That(Probe.Heard, Is.Empty, "a whisper went out.");

            Probe.Spoken.Clear();
            SEntMan.System<RadioSystem>().SendRadioMessage(_other, "on our way", Shortband, _other);
            Assert.That(Probe.Spoken, Has.Exactly(1).Matches<(EntityUid Source, string Message)>(line => line.Source == _ipc.Owner && line.Message.Contains("on our way", StringComparison.OrdinalIgnoreCase)),
                "the reply wasn't played.");
        });

        // The line is up.
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_ipc.Comp.Line, Is.Null, "the line never closes.");
            Probe.Heard.Clear();
            Say("is anyone there");
            Assert.That(Probe.Heard, Is.Empty, "relayed after the line closed.");
            Assert.That(SEntMan.System<WGPatchThroughSystem>().TryOffer(_ipc, _guest, Shortband), Is.False, "no wait between lines.");
        });
    }

    [Test]
    public async Task WalkingOffDropsIt()
    {
        await SpawnThree();
        await OpenLine();
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetCoordinates(_guest, SEntMan.GetComponent<TransformComponent>(_ipc).Coordinates.Offset(new Vector2(-1f, 0f))));
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(_ipc.Comp.Line, Is.Null, "the line held while the guest walked about."));
    }

    [Test]
    public async Task LosingTheKeyDropsIt()
    {
        await SpawnThree();
        await OpenLine();
        await Server.WaitAssertion(() =>
        {
            SEntMan.GetComponent<IntrinsicRadioTransmitterComponent>(_ipc).Channels.Clear();
            Say("still here");
            Assert.That(Probe.Heard, Is.Empty, "sent on a channel the IPC no longer has.");
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_ipc.Comp.Line, Is.Null);
            _ipc.Comp.NextLine = TimeSpan.Zero;
            Assert.That(SEntMan.System<WGPatchThroughSystem>().TryOffer(_ipc, _guest, Shortband), Is.False, "offered a channel without its key.");
        });
    }

    [Test]
    public async Task JammersAndMutesCount()
    {
        await SpawnThree();
        await OpenLine();
        await Server.WaitAssertion(() =>
        {
            var jammer = SEntMan.SpawnAttachedTo("RadioJammer", SEntMan.GetComponent<TransformComponent>(_ipc).Coordinates);
            SEntMan.EnsureComponent<ActiveRadioJammerComponent>(jammer);
            Say("can you hear me");
            Assert.That(Probe.Heard, Is.Empty, "the line got past a jammer.");
            SEntMan.DeleteEntity(jammer);

            SEntMan.EnsureComponent<MutedComponent>(_guest);
            Say("can you hear me now");
            Assert.That(Probe.Heard, Is.Empty, "a muted guest spoke on the radio.");

            SEntMan.RemoveComponent<MutedComponent>(_guest);
            SEntMan.EnsureComponent<MutedComponent>(_ipc);
            Say("and now");
            Assert.That(Probe.Heard, Is.Empty, "a muted IPC sent someone else's words.");
        });
    }

    private async Task SpawnThree()
    {
        var map = await CreateTestMap();
        await Server.WaitPost(() =>
        {
            var ipc = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            _ipc = (ipc, SEntMan.GetComponent<WGPatchThroughComponent>(ipc));
            _ipc.Comp.Length = TimeSpan.FromSeconds(3);
            _guest = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(1f, 0f)));

            // Far enough away to hear nothing but the radio.
            _other = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(40f, 0f)));
            SEntMan.EnsureComponent<ActiveRadioComponent>(_other).Channels.Add(Shortband);
            SEntMan.EnsureComponent<WGPatchProbeComponent>(_other);
            Probe.Heard.Clear();
            Probe.Spoken.Clear();
        });
        await RunTicksSync(2);
    }

    private async Task OpenLine()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<WGPatchThroughSystem>().TryOffer(_ipc, _guest, Shortband), Is.True);
            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept(_guest, Alert), Is.True);
            Assert.That(_ipc.Comp.Line, Is.Not.Null);
            Probe.Heard.Clear();
        });
    }

    private void Say(string words, InGameICChatType type = InGameICChatType.Speak)
    {
        SEntMan.System<ChatSystem>().TrySendInGameICMessage(_guest, words, type, ChatTransmitRange.Normal);
    }
}

/// <summary>Marks a test radio whose lines are recorded as others see them.</summary>
[RegisterComponent]
public sealed partial class WGPatchProbeComponent : Component;

/// <summary>Test-only: what probed radios receive, and what anyone says out loud.</summary>
public sealed partial class WGPatchProbeSystem : EntitySystem
{
    public readonly List<string> Heard = new();
    public readonly List<(EntityUid Source, string Message)> Spoken = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPatchProbeComponent, RadioReceiveEvent>(OnReceive);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
    }

    private void OnReceive(Entity<WGPatchProbeComponent> ent, ref RadioReceiveEvent args)
    {
        Heard.Add(args.OriginalChatMsg.WrappedMessage);
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        Spoken.Add((args.Source, args.Message));
    }
}
