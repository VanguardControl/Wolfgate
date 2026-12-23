#nullable enable
using System;
using Content.Server._WG.HeldBreath;
using Content.Server._WG.RaceVox.ShutThroat;
using Content.Server.Chat.Systems;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Atmos;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceVox;

/// <summary>A shut throat keeps oxygen out, costs more in a fight, comes back in nitrogen and leaves only a whisper.</summary>
[TestFixture]
[TestOf(typeof(WGShutThroatSystem))]
public sealed class ShutThroatTest
{
    [Test]
    public async Task OxygenDoesNoHarmWhileItIsShut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var held = entMan.System<WGHeldBreathSystem>();
        var map = await VoxTestKit.AirDeck(pair);
        EntityUid shut = default, open = default;

        await server.WaitAssertion(() =>
        {
            shut = VoxTestKit.Place(entMan, map, VoxTestKit.Vox, 1, 1);
            open = VoxTestKit.Place(entMan, map, VoxTestKit.Vox, 4, 1);
            Assert.That(held.TryHold((shut, entMan.GetComponent<WGHeldBreathComponent>(shut))), Is.True);
            Assert.That(held.TimeLeft(shut).TotalSeconds, Is.EqualTo(90).Within(0.1));
        });
        await pair.RunSeconds(15);

        await server.WaitAssertion(() =>
        {
            Assert.That(VoxTestKit.Poison(entMan, open), Is.Positive, "station air doesn't poison a Vox after all");
            Assert.That(VoxTestKit.Poison(entMan, shut), Is.Zero, "oxygen got past a shut throat");
            Assert.That(held.IsHolding(shut), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FightingUsesItUpAndNitrogenBringsItBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var held = entMan.System<WGHeldBreathSystem>();
        var map = await VoxTestKit.AirDeck(pair);
        EntityUid vox = default;
        WGHeldBreathComponent breath = default!;

        await server.WaitAssertion(() =>
        {
            vox = VoxTestKit.Place(entMan, map, VoxTestKit.Vox, 1, 1);
            breath = entMan.GetComponent<WGHeldBreathComponent>(vox);
            Assert.That(held.TryHold((vox, breath)), Is.True);

            var swing = new MeleeAttackEvent(vox);
            entMan.EventBus.RaiseLocalEvent(vox, ref swing);
            Assert.That(held.TimeLeft(vox).TotalSeconds, Is.EqualTo(86).Within(0.1), "a swing costs nothing extra");
            entMan.EventBus.RaiseLocalEvent(vox, ref swing);
            Assert.That(held.TimeLeft(vox).TotalSeconds, Is.EqualTo(86).Within(0.1), "two swings at once cost more than twice the time");

            held.Spend((vox, breath), TimeSpan.FromSeconds(90));
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(held.IsHolding(vox), Is.False, "it stayed shut with nothing left");
            Assert.That(held.TryHold((vox, breath)), Is.False, "it shut again at once");
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(breath.Store, Is.Zero, "oxygen refilled it");
            VoxTestKit.SetAir(entMan, map, 0f, Atmospherics.MolesCellStandard);
        });
        await pair.RunSeconds(20);

        await server.WaitAssertion(() => Assert.That(breath.Store, Is.InRange(4f, 8f), "20 seconds of nitrogen should give about 7 back"));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyAWhisperGetsOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var held = entMan.System<WGHeldBreathSystem>();
        var map = await VoxTestKit.VoxDeck(pair);

        await server.WaitAssertion(() =>
        {
            var chat = server.System<ChatSystem>();
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var spoken = prototypes.Index<LanguagePrototype>("TauCetiBasic");
            var sign = prototypes.Index<LanguagePrototype>("Sign");
            var vox = VoxTestKit.Place(entMan, map, VoxTestKit.Vox, 1, 1);
            var breath = entMan.GetComponent<WGHeldBreathComponent>(vox);

            Assert.That(chat.WgVoiceIsQuiet(vox, spoken), Is.False);
            Assert.That(held.TryHold((vox, breath)), Is.True);
            Assert.That(chat.WgVoiceIsQuiet(vox, spoken), Is.True);
            Assert.That(chat.WgVoiceIsQuiet(vox, sign), Is.False, "signing needs no throat");
            held.Release((vox, breath));
            Assert.That(chat.WgVoiceIsQuiet(vox, spoken), Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
