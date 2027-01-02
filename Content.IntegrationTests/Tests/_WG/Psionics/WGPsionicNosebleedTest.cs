#nullable enable
using System.Linq;
using Content.Client.Popups;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.BloodColour;
using Content.Server._WG.Psionics.Response;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Shared._WG.ChatFormatting;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Fluids.Components;
using Content.Shared.Popups;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>A nosebleed is written in the colour of the blood it is, over the head and in chat, and drips the same blood.</summary>
[TestFixture]
[TestOf(typeof(WGFieldResponseSystem))]
public sealed class WGPsionicNosebleedTest
{
    private const string Line = "wg-response-nosebleed";
    private const string NoBlood = "wg-response-nosebleed-none";

    /// <summary>The chat's dark background, which a colour has to stand out from.</summary>
    private const int ChatBackground = 0x2B2B2B;

    [TestCase("MobHuman", null)]
    [TestCase("MobArachnid", null)]
    [TestCase("MobGoblin", null)]
    [TestCase("MobHuman", "#7BE08A")]
    [TestCase("MobHuman", "#160B3A")]
    public async Task ItIsTheColourOfTheirOwnBlood(string species, string? picked)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var solutions = server.System<SharedSolutionContainerSystem>();
        var mob = await Embody(pair, species);
        var own = Color.White;

        await server.WaitAssertion(() =>
        {
            var blood = entMan.GetComponent<BloodstreamComponent>(mob);
            own = server.ProtoMan.Index<ReagentPrototype>(blood.BloodReagent).SubstanceColor;
            if (picked != null)
                server.System<WGBloodColourSystem>().SetColour(mob, own = Color.FromHex(picked));

            server.System<WGFieldResponseSystem>().Nosebleed(mob);

            var puddles = entMan.EntityQueryEnumerator<PuddleComponent>();
            Assert.That(puddles.MoveNext(out var puddle, out var spilt), "there is no drop on the floor.");
            Assert.That(solutions.TryGetSolution(puddle, spilt!.SolutionName, out _, out var drop));
            Assert.That(drop!.GetColor(server.ProtoMan), Is.EqualTo(own), "the drop isn't their blood's colour.");
            Assert.That(drop.Contents.Single().Reagent.EnsureReagentData().OfType<DnaData>().Any(), "nobody could tell whose drop it is.");
        });

        var label = await Told(pair, Line);
        await client.WaitAssertion(() =>
        {
            Assert.That(label.WgColor, Is.Not.Null, "the words weren't in their blood's colour.");
            var words = WGChatStyle.Pack(label.WgColor!.Value);
            Assert.That(WGChatContrast.Ratio(words, ChatBackground), Is.GreaterThan(2.9f), "the words are too dark to read.");
            if (WGChatContrast.Ratio(WGChatStyle.Pack(own), ChatBackground) >= 3f)
                Assert.That(words, Is.EqualTo(WGChatStyle.Pack(own)), "a colour that reads well was changed.");
            else
                Assert.That(Hue(label.WgColor.Value), Is.EqualTo(Hue(own)).Within(0.03f), "the words became another colour.");

            var chat = client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
            var said = chat.History.Last(line => line.Msg.Message == label.Text).Msg.WrappedMessage;
            Assert.That(said, Does.Contain($"[color={label.WgColor.Value.ToHexNoAlpha()}]"), "their chat has it in another colour.");
        });

        await server.WaitPost(() => entMan.DeleteEntity(mob));
        await pair.CleanReturnAsync();
    }

    /// <summary>A skeleton has nothing to bleed, and is told so without any red.</summary>
    [Test]
    public async Task ABodyWithNoBloodFindsNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var mob = await Embody(pair, "MobSkeletonPerson");

        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.HasComponent<BloodstreamComponent>(mob), Is.False, "a skeleton has blood now. Pick another body.");
            server.System<WGFieldResponseSystem>().Nosebleed(mob);
            Assert.That(server.EntMan.Count<PuddleComponent>(), Is.Zero, "a body without blood dripped.");
        });

        var label = await Told(pair, NoBlood);
        Assert.That(label.WgColor, Is.Null);
        Assert.That(label.Type, Is.EqualTo(PopupType.Medium), "a warning of this kind is red, and there is no blood.");

        await server.WaitPost(() => server.EntMan.DeleteEntity(mob));
        await pair.CleanReturnAsync();
    }

    /// <summary>Puts the player into a new body on a map with air, and waits until their client is in it as well.</summary>
    private static async Task<EntityUid> Embody(TestPair pair, string prototype)
    {
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var mob = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = server.EntMan.SpawnAttachedTo(prototype, map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
        });

        var there = false;
        for (var tick = 0; tick < 300 && !there; tick++)
        {
            await pair.RunTicksSync(1);
            await client.WaitPost(() => there = client.AttachedEntity is { } self && client.EntMan.GetNetEntity(self) == server.EntMan.GetNetEntity(mob));
        }

        Assert.That(there, "the client never got into the body.");
        return mob;
    }

    /// <summary>Waits for a line over somebody's head on the client's screen.</summary>
    private static async Task<PopupSystem.WorldPopupLabel> Told(TestPair pair, string line)
    {
        PopupSystem.WorldPopupLabel? label = null;
        for (var tick = 0; tick < 300 && label == null; tick++)
        {
            await pair.RunTicksSync(1);
            await pair.Client.WaitPost(() => label = pair.Client.System<PopupSystem>().WorldLabels
                .FirstOrDefault(shown => shown.Text == pair.Client.ResolveDependency<ILocalizationManager>().GetString(line)));
        }

        Assert.That(label, Is.Not.Null, $"nobody was told {line}.");
        return label!;
    }

    private static float Hue(Color colour)
    {
        return Color.ToHsv(colour).X;
    }
}
