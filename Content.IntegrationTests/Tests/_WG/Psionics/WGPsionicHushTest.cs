using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Noise;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Hush;
using Content.Server._WG.ChatFormatting;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Systems;
using Content.Server.Radio;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Hush;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.Movement.Components;
using Content.Shared.Radio;
using Content.Shared.Speech;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The Hush discipline: each power does what it says, refuses and refunds when it should, and ends.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicHushSystem))]
public sealed class WGPsionicHushTest
{
    private const string Discipline = "WGPsionicHush";

    [Test]
    public async Task HushTakesAVoiceAndGivesItBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var hush = server.System<WGPsionicHushSystem>();
        var blocker = server.System<ActionBlockerSystem>();
        var mob = EntityUid.Invalid;
        var victim = EntityUid.Invalid;
        WGPsionComponent psion = default!;

        await server.WaitAssertion(() =>
        {
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(300f, 300f), map.MapId));
            victim = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(302f, 300f), map.MapId));
            var ent = psionics.MakePsion(mob, 1, Discipline).Value;
            psion = ent.Comp;
            psionics.SetHolds(ent, 1);

            Assert.That(psionics.TryCast(ent, "WGPsionicHush", mob, null), Is.False, "a psion hushed themself.");
            Assert.That(psion.Holds, Is.EqualTo(1), "a refused Hush was not refunded.");

            Assert.That(psionics.TryCast(ent, "WGPsionicHush", victim, null), "Hush failed on a person in sight.");
            Assert.That(psion.Holds, Is.Zero);
            Assert.That(hush.IsHushed(victim));
            Assert.That(blocker.CanSpeak(victim), Is.False, "the hushed can still speak.");
            Assert.That(psionics.TryCast(ent, "WGPsionicHush", victim, null), Is.False, "Hush went through with no Holds.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 31f));
        await server.WaitAssertion(() =>
        {
            Assert.That(hush.IsHushed(victim), Is.False, "Hush outlasted its thirty seconds.");
            Assert.That(blocker.CanSpeak(victim));
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(victim);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A psion sounds like whoever they took the voice from, on the radio too, holds one voice at a time and gives it back.</summary>
    [Test]
    public async Task AStolenVoiceSpeaksForThePsion()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var chat = server.System<ChatSystem>();
        var meta = server.System<MetaDataSystem>();
        var psionics = server.System<WGPsionicsSystem>();
        var hush = server.System<WGPsionicHushSystem>();

        TransformSpeakerNameEvent Heard(EntityUid uid, bool radio)
        {
            var heard = new TransformSpeakerNameEvent(uid, entMan.GetComponent<MetaDataComponent>(uid).EntityName) { FromRadio = radio };
            entMan.EventBus.RaiseLocalEvent(uid, heard);
            return heard;
        }

        await server.WaitAssertion(() =>
        {
            var mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(300f, 330f), map.MapId));
            var captain = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(302f, 330f), map.MapId));
            var other = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(302f, 332f), map.MapId));
            meta.SetEntityName(mob, "Ann");
            meta.SetEntityName(captain, "Annabel Reyes");
            meta.SetEntityName(other, "Tolliver");
            entMan.EnsureComponent<WGVoiceColorComponent>(captain).Colors = new[] { 0x3366CC };
            entMan.EnsureComponent<WGVoiceColorComponent>(mob).Colors = new[] { 0xCC3333 };
            entMan.GetComponent<SpeechComponent>(captain).SpeechVerb = "Skeleton";
            var usual = entMan.GetComponent<SpeechComponent>(mob).SpeechVerb;
            var ent = psionics.MakePsion(mob, 2, Discipline)!.Value;
            psionics.SetHolds(ent, 5);

            Assert.That(psionics.TryCast(ent, "WGPsionicHush", captain, null));
            foreach (var radio in new[] { false, true })
            {
                var heard = Heard(mob, radio);
                Assert.That(heard.VoiceName, Is.EqualTo("Annabel Reyes"), "the psion still sounds like themself.");
                Assert.That(heard.WgDisguised, Is.False, "the voice came without its colours.");
            }

            Assert.That(entMan.GetComponent<WGVoiceColorComponent>(mob).Colors, Is.EqualTo(new[] { 0x3366CC }));
            Assert.That(entMan.GetComponent<SpeechComponent>(mob).SpeechVerb.Id, Is.EqualTo("Skeleton"));
            Assert.That(chat.WgOwnVoice(mob), Is.False, "their own face came with the stolen voice.");

            // One voice at a time.
            Assert.That(psionics.TryCast(ent, "WGPsionicHush", other, null));
            Assert.That(hush.IsHushed(captain), Is.False, "the first voice never went back.");
            Assert.That(hush.IsHushed(other));
            Assert.That(Heard(mob, false).VoiceName, Is.EqualTo("Tolliver"));

            // Nobody can take what isn't there.
            var second = psionics.MakePsion(captain, 2, Discipline)!.Value;
            psionics.SetHolds(second, 5);
            Assert.That(psionics.TryCast(second, "WGPsionicHush", other, null), Is.False, "a voice was taken twice.");

            // Hushed in their turn, they lose their own voice, and the borrowed one goes home.
            Assert.That(psionics.TryCast(second, "WGPsionicHush", mob, null));
            Assert.That(hush.IsHushed(other), Is.False, "a borrowed voice was stolen on.");
            Assert.That(Heard(captain, false).VoiceName, Is.EqualTo("Ann"));
            Assert.That(Heard(mob, false).VoiceName, Is.EqualTo("Ann"));
            Assert.That(entMan.GetComponent<WGVoiceColorComponent>(mob).Colors, Is.EqualTo(new[] { 0xCC3333 }), "they never got their own colours back.");
            Assert.That(entMan.GetComponent<SpeechComponent>(mob).SpeechVerb, Is.EqualTo(usual));

            server.System<WGPsionicStolenVoiceSystem>().Return(captain);
            Assert.That(hush.IsHushed(mob), Is.False);
            Assert.That(entMan.GetComponent<SpeechComponent>(captain).SpeechVerb.Id, Is.EqualTo("Skeleton"));
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(captain);
            entMan.DeleteEntity(other);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StillwaterSilencesAndShattersUnderFire()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var silences = server.System<WGPsionicSilenceSystem>();
        var noise = server.System<WGNoiseSystem>();
        var blocker = server.System<ActionBlockerSystem>();
        var mob = EntityUid.Invalid;
        var bystander = EntityUid.Invalid;
        var spot = new Vector2(-300f, 300f);

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(spot, map.MapId));
            bystander = entMan.Spawn("MobHuman", new MapCoordinates(spot + new Vector2(1f, 0f), map.MapId));
            var ent = psionics.MakePsion(mob, 2, Discipline).Value;
            psionics.SetHolds(ent, 2);

            Assert.That(psionics.TryCast(ent, "WGPsionicStillwater", null, new EntityCoordinates(map.MapUid, spot + new Vector2(0.5f, 0f))));
            Assert.That(ent.Comp.Holds, Is.Zero);
            Assert.That(silences.InSilence(bystander), "the bystander isn't inside the bubble.");
            Assert.That(entMan.HasComponent<WGPsionicSilencedComponent>(bystander), "the bubble didn't silence the bystander.");
            Assert.That(blocker.CanSpeak(bystander), Is.False, "a voice works inside the bubble.");

            var listen = psionics.Listen(mob);
            Assert.That(listen.Loudness, Is.Zero, "the bubble isn't quiet for the psion.");
            Assert.That(listen.Multiplier, Is.GreaterThan(1f), "the psion doesn't draw as if sunk inside the bubble.");

            // Four shots inside shatter it.
            for (var i = 0; i < 4; i++)
            {
                noise.Make(new MapCoordinates(spot, map.MapId), 10f, WGNoiseKind.Gunfire, 0.3f);
            }
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Count<WGPsionicSilenceComponent>(), Is.Zero, "four shots didn't shatter the bubble.");
            Assert.That(silences.InSilence(bystander), Is.False);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 1.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicSilencedComponent>(bystander), Is.False, "the silence outlived the bubble.");
            Assert.That(blocker.CanSpeak(bystander), "the bystander's voice didn't come back.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(bystander);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SeveranceCutsTheRadioAndRefundsOnNobody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var psionics = server.System<WGPsionicsSystem>();
        var severance = server.System<WGPsionicSeveranceSystem>();
        var mob = EntityUid.Invalid;
        var victim = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(300f, -300f), map.MapId));
            victim = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(302f, -300f), map.MapId));
            var ent = psionics.MakePsion(mob, 4, Discipline).Value;
            psionics.SetHolds(ent, 4);

            Assert.That(psionics.TryCast(ent, "WGPsionicSeverance", null, new EntityCoordinates(map.MapUid, new Vector2(320f, -300f))),
                Is.False, "Severance went through on an empty spot.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(4), "a Severance that found nobody was not refunded.");

            Assert.That(psionics.TryCast(ent, "WGPsionicSeverance", victim, null));
            Assert.That(ent.Comp.Holds, Is.EqualTo(1));
            Assert.That(severance.IsSevered(victim));
            Assert.That(severance.IsSevered(mob), Is.False, "the psion cut themself off.");

            var channel = protoMan.Index<RadioChannelPrototype>("Common");
            var send = new RadioSendAttemptEvent(channel, victim, channel.Frequency);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref send);
            Assert.That(send.Cancelled, "a severed radio still sends.");

            var receive = new RadioReceiveAttemptEvent(channel, mob, victim);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref receive);
            Assert.That(receive.Cancelled, "a severed radio still receives.");

            severance.Mend(victim);
            Assert.That(severance.IsSevered(victim), Is.False);
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(victim);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DeadAirSlowsTheUngiftedAndLifts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var silences = server.System<WGPsionicSilenceSystem>();
        var mob = EntityUid.Invalid;
        var bystander = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-300f, -300f), map.MapId));
            bystander = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-295f, -300f), map.MapId));
            var ent = psionics.MakePsion(mob, 6, Discipline).Value;
            psionics.SetHolds(ent, 6);
            Assert.That(ent.Comp.Powers, Does.Contain(new ProtoId<WGPsionicPowerPrototype>("WGPsionicDeadAir")));

            Assert.That(psionics.TryCast(ent, "WGPsionicDeadAir", null, null));
            Assert.That(ent.Comp.Holds, Is.Zero);
            Assert.That(silences.TryGetSilence(bystander, out var field) && field.Comp.Total, "the bystander isn't inside Dead Air.");
        });

        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGPsionicSilencedComponent>(bystander).Slow, Is.LessThan(1f), "Dead Air didn't sit wrong with a bystander.");
            Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(bystander).WalkSpeedModifier, Is.LessThan(1f));
            Assert.That(entMan.GetComponent<WGPsionicSilencedComponent>(mob).Slow, Is.EqualTo(1f), "Dead Air slowed its own psion.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 21f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Count<WGPsionicSilenceComponent>(), Is.Zero, "Dead Air outlasted its twenty seconds.");
            Assert.That(entMan.HasComponent<WGPsionicSilencedComponent>(bystander), Is.False);
            Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(bystander).WalkSpeedModifier, Is.EqualTo(1f).Within(0.01f));
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(bystander);
        });

        await pair.CleanReturnAsync();
    }
}
